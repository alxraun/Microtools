using System.Collections.Generic;
using Verse;

namespace Microtools.Features.DirectHaul
{
    public partial class PlacementService
    {
        private readonly Dictionary<IntVec3, Thing> _cellOwners = [];
        private readonly Dictionary<Thing, Thing> _moveParents = [];
        private readonly Queue<Thing> _moveQueue = new();
        private readonly PriorityQueue<Thing, long> _longMoveQueue = new();
        private readonly Dictionary<Thing, long> _longMoveCosts = [];
        private const int LongMoveSearchBudget = 32_768;
        private readonly List<Thing> _longMoves = [];

        private static readonly IntVec3[] LocalMoveOffsets =
        [
            new(0, 0, 0), new(-1, 0, 0), new(0, 0, -1), new(0, 0, 1), new(1, 0, 0),
            new(-1, 0, -1), new(-1, 0, 1), new(1, 0, -1), new(1, 0, 1),
        ];

        private static readonly IntVec3[] TwoCellMoveOffsets =
        [
            .. LocalMoveOffsets,
            new(-2, 0, 0), new(0, 0, -2), new(0, 0, 2), new(2, 0, 0),
        ];


        private Dictionary<Thing, IntVec3> MatchPlacementCells(
            IReadOnlyList<Thing> things,
            IReadOnlyList<IntVec3> cells,
            IReadOnlyDictionary<Thing, IntVec3> previous
        )
        {
            var result = new Dictionary<Thing, IntVec3>(cells.Count);
            _cellOwners.Clear();
            foreach (var cell in cells)
            {
                _cellOwners.Add(cell, null);
            }
            foreach (var thing in things)
            {
                if (thing != null && previous.TryGetValue(thing, out var cell)
                    && _cellOwners.TryGetValue(cell, out var owner) && owner == null)
                {
                    SetOwner(thing, cell, result);
                }
            }
            bool useBottleneck = cells.Count == things.Count && previous.Count == things.Count
                && things.Count <= BottleneckLimit;
            // A large change in the shape is cheaper to solve as one batch than
            // as many independent local searches that traverse the same cells.
            bool batchMatching = useBottleneck && cells.Count - result.Count >= 16;
            if (!batchMatching)
            {
                int localSearchBudget = 65_536;
                RouteLocalMoves(things, cells.Count, previous, result, LocalMoveOffsets, ref localSearchBudget);
                RouteLocalMoves(things, cells.Count, previous, result, TwoCellMoveOffsets, ref localSearchBudget);
            }

            // Prefer previously visible items if there are temporarily too few valid cells.
            int searchBudget = batchMatching ? 0 : LongMoveSearchBudget;
            _longMoves.Clear();
            foreach (var thing in things)
            {
                if (result.Count == cells.Count)
                {
                    break;
                }
                if (thing != null && !result.ContainsKey(thing)
                    && previous.TryGetValue(thing, out var origin))
                {
                    RouteLongMove(thing, origin, cells, previous, result, ref searchBudget);
                }
            }
            if (!batchMatching && searchBudget < LongMoveSearchBudget)
            {
                ReduceLongestMoves(things, previous, result);
            }

            int nextCell = 0;
            foreach (var thing in things)
            {
                if (result.Count == cells.Count)
                {
                    break;
                }
                if (thing != null && !result.ContainsKey(thing))
                {
                    while (_cellOwners[cells[nextCell]] != null)
                    {
                        nextCell++;
                    }
                    SetOwner(thing, cells[nextCell++], result);
                }
            }
            if (useBottleneck && result.Count == things.Count && (batchMatching || _longMoves.Count > 0))
            {
                ImproveBottleneck(things, cells, previous, result);
            }
            return result;
        }

        private void RouteLocalMoves(
            IReadOnlyList<Thing> things,
            int targetCount,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned,
            IntVec3[] offsets,
            ref int budget
        )
        {
            foreach (var thing in things)
            {
                if (assigned.Count == targetCount || budget < offsets.Length)
                {
                    break;
                }
                if (thing != null && !assigned.ContainsKey(thing) && previous.ContainsKey(thing))
                {
                    TryRouteLocalMove(thing, previous, assigned, offsets, ref budget);
                }
            }
        }

        private void TryRouteLocalMove(
            Thing start,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned,
            IntVec3[] offsets,
            ref int budget
        )
        {
            _moveParents.Clear();
            _moveQueue.Clear();
            _moveParents.Add(start, null);
            _moveQueue.Enqueue(start);
            while (budget >= offsets.Length && _moveQueue.Count > 0)
            {
                budget -= offsets.Length;
                var mover = _moveQueue.Dequeue();
                var origin = previous[mover];
                foreach (var offset in offsets)
                {
                    var cell = origin + offset;
                    if (!_cellOwners.TryGetValue(cell, out var owner))
                    {
                        continue;
                    }
                    if (owner == null)
                    {
                        ApplyMoveChain(mover, cell, assigned);
                        return;
                    }
                    if (_moveParents.TryAdd(owner, mover))
                    {
                        _moveQueue.Enqueue(owner);
                    }
                }
            }
        }

        private void ApplyMoveChain(
            Thing mover,
            IntVec3 cell,
            Dictionary<Thing, IntVec3> assigned
        )
        {
            while (_moveParents[mover] is Thing parent)
            {
                var vacated = assigned[mover];
                SetOwner(mover, cell, assigned);
                cell = vacated;
                mover = parent;
            }
            SetOwner(mover, cell, assigned);
        }

        private void RouteLongMove(
            Thing start,
            IntVec3 origin,
            IReadOnlyList<IntVec3> cells,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned,
            ref int searchBudget
        )
        {
            var nearest = IntVec3.Invalid;
            long bestDistance = long.MaxValue;
            foreach (var cell in cells)
            {
                if (_cellOwners[cell] == null)
                {
                    long distance = DistanceSquared(origin, cell);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        nearest = cell;
                    }
                }
            }

            if (searchBudget < cells.Count)
            {
                SetOwner(start, nearest, assigned);
                return;
            }

            _moveParents.Clear();
            _moveParents.Add(start, null);
            _longMoveCosts.Clear();
            _longMoveCosts.Add(start, 0);
            _longMoveQueue.Clear();
            _longMoveQueue.Enqueue(start, 0);

            // Find an augmenting path whose longest edge is shorter than the direct move.
            // Cap dense scans per preview, so large selections have a bounded fallback.
            while (searchBudget >= cells.Count && _longMoveQueue.TryDequeue(out var mover, out long cost))
            {
                if (cost != _longMoveCosts[mover])
                {
                    continue;
                }
                if (cost >= bestDistance)
                {
                    break;
                }

                searchBudget -= cells.Count;
                foreach (var cell in cells)
                {
                    long nextCost = System.Math.Max(cost, DistanceSquared(previous[mover], cell));
                    if (nextCost >= bestDistance)
                    {
                        continue;
                    }
                    var owner = _cellOwners[cell];
                    if (owner == null)
                    {
                        bestDistance = nextCost;
                        nearest = cell;
                        start = mover;
                    }
                    else if (!_longMoveCosts.TryGetValue(owner, out long existing) || nextCost < existing)
                    {
                        _longMoveCosts[owner] = nextCost;
                        _moveParents[owner] = mover;
                        _longMoveQueue.Enqueue(owner, nextCost);
                    }
                }
            }
            ApplyMoveChain(start, nearest, assigned);
        }

        private void ReduceLongestMoves(
            IReadOnlyList<Thing> things,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned
        )
        {
            foreach (var thing in things)
            {
                if (thing != null && previous.TryGetValue(thing, out var origin)
                    && assigned.TryGetValue(thing, out var target)
                    && DistanceSquared(origin, target) > 4)
                {
                    _longMoves.Add(thing);
                }
            }

            // Rebalance residual long moves by exchanging targets when both resulting
            // moves are shorter than the larger old move.
            int pairsLeft = 8_192;
            for (int i = 0; i < _longMoves.Count && pairsLeft > 0; i++)
            {
                var a = _longMoves[i];
                var fromA = previous[a];
                var toA = assigned[a];
                long distanceA = DistanceSquared(fromA, toA);
                foreach (var b in things)
                {
                    if (distanceA <= 4 || pairsLeft == 0)
                    {
                        break;
                    }
                    pairsLeft--;
                    if (b == null || b == a || !previous.TryGetValue(b, out var fromB)
                        || !assigned.TryGetValue(b, out var toB))
                    {
                        continue;
                    }
                    long distanceB = DistanceSquared(fromB, toB);
                    long newDistanceA = DistanceSquared(fromA, toB);
                    long newDistanceB = DistanceSquared(fromB, toA);
                    if (System.Math.Max(newDistanceA, newDistanceB) < System.Math.Max(distanceA, distanceB))
                    {
                        SetOwner(a, toB, assigned);
                        SetOwner(b, toA, assigned);
                        toA = toB;
                        distanceA = newDistanceA;
                    }
                }
            }
        }

        private static long DistanceSquared(IntVec3 from, IntVec3 to)
        {
            long dx = to.x - (long)from.x;
            long dz = to.z - (long)from.z;
            return dx * dx + dz * dz;
        }

        private void SetOwner(Thing thing, IntVec3 cell, Dictionary<Thing, IntVec3> assigned)
        {
            _cellOwners[cell] = thing;
            assigned[thing] = cell;
        }
    }
}
