using System;
using System.Collections.Generic;
using Verse;

namespace Microtools.Features.DirectHaul
{
    public partial class PlacementService
    {
        private const int BottleneckLimit = 256;
        private const int BottleneckEdgeBudget = 1_048_576;
        private readonly Dictionary<IntVec3, int> _targetIndices = [];
        private long[] _edgeCosts = [];
        private int[] _eligibleSlots = [];
        private readonly int[] _eligibleSlotCounts = new int[BottleneckLimit];
        private readonly int[] _currentSlots = new int[BottleneckLimit];
        private readonly int[] _trialSlots = new int[BottleneckLimit];
        private readonly int[] _slotOwners = new int[BottleneckLimit];
        private readonly int[] _slotParents = new int[BottleneckLimit];
        private readonly int[] _slotEpochs = new int[BottleneckLimit];
        private readonly int[] _itemQueue = new int[BottleneckLimit];
        private readonly long[] _minSlotCosts = new long[BottleneckLimit];

        private void ImproveBottleneck(
            IReadOnlyList<Thing> things,
            IReadOnlyList<IntVec3> cells,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned
        )
        {
            int count = things.Count;
            if (count > BottleneckLimit || count != cells.Count)
            {
                return;
            }

            long currentMaximum = 0;
            foreach (var thing in things)
            {
                if (!previous.TryGetValue(thing, out var origin))
                {
                    return;
                }
                currentMaximum = Math.Max(currentMaximum, DistanceSquared(origin, assigned[thing]));
            }
            if (currentMaximum <= 9)
            {
                return;
            }

            _targetIndices.Clear();
            for (int slot = 0; slot < count; slot++)
            {
                _targetIndices.Add(cells[slot], slot);
            }
            if (_edgeCosts.Length < count * count)
            {
                _edgeCosts = new long[count * count];
                _eligibleSlots = new int[count * count];
            }

            long lower = BuildCosts(things, cells, previous, assigned);
            int remaining = BottleneckEdgeBudget;
            while (lower < currentMaximum && remaining > 0)
            {
                // First try within a cell of the geometric lower bound.
                double acceptableRadius = Math.Sqrt(lower) + 1;
                long threshold = Math.Min(currentMaximum - 1, (long)(acceptableRadius * acceptableRadius));
                if (TryMatchWithin(count, threshold, ref remaining))
                {
                    for (int item = 0; item < count; item++)
                    {
                        SetOwner(things[item], cells[_trialSlots[item]], assigned);
                    }
                    return;
                }
                lower = threshold + 1;
            }
        }

        private long BuildCosts(
            IReadOnlyList<Thing> things,
            IReadOnlyList<IntVec3> cells,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned
        )
        {
            int count = things.Count;
            Array.Fill(_minSlotCosts, long.MaxValue, 0, count);
            long lower = 0;
            for (int item = 0; item < count; item++)
            {
                var thing = things[item];
                _currentSlots[item] = _targetIndices[assigned[thing]];
                var origin = previous[thing];
                long nearest = long.MaxValue;
                for (int slot = 0; slot < count; slot++)
                {
                    long cost = DistanceSquared(origin, cells[slot]);
                    _edgeCosts[item * count + slot] = cost;
                    nearest = Math.Min(nearest, cost);
                    _minSlotCosts[slot] = Math.Min(_minSlotCosts[slot], cost);
                }
                lower = Math.Max(lower, nearest);
            }
            for (int slot = 0; slot < count; slot++)
            {
                lower = Math.Max(lower, _minSlotCosts[slot]);
            }
            return lower;
        }

        private bool TryMatchWithin(int count, long threshold, ref int remaining)
        {
            if (remaining < count * count)
            {
                remaining = 0;
                return false;
            }
            remaining -= count * count;
            Array.Fill(_slotOwners, -1, 0, count);
            Array.Fill(_trialSlots, -1, 0, count);
            Array.Clear(_slotEpochs, 0, count);
            for (int item = 0; item < count; item++)
            {
                int row = item * count;
                int eligible = 0;
                for (int candidate = 0; candidate < count; candidate++)
                {
                    if (_edgeCosts[row + candidate] <= threshold)
                    {
                        _eligibleSlots[row + eligible++] = candidate;
                    }
                }
                _eligibleSlotCounts[item] = eligible;
                int slot = _currentSlots[item];
                if (_edgeCosts[row + slot] <= threshold)
                {
                    _trialSlots[item] = slot;
                    _slotOwners[slot] = item;
                }
            }
            for (int item = 0; item < count; item++)
            {
                if (_trialSlots[item] < 0 && !FindPath(item, count, ref remaining))
                {
                    return false;
                }
            }
            return true;
        }

        private bool FindPath(int start, int count, ref int remaining)
        {
            int epoch = start + 1;
            int head = 0;
            int tail = 0;
            _itemQueue[tail++] = start;
            while (head < tail)
            {
                int mover = _itemQueue[head++];
                int eligible = _eligibleSlotCounts[mover];
                if (remaining < eligible)
                {
                    remaining = 0;
                    return false;
                }
                remaining -= eligible;
                int row = mover * count;
                for (int i = 0; i < eligible; i++)
                {
                    int slot = _eligibleSlots[row + i];
                    if (_slotEpochs[slot] == epoch)
                    {
                        continue;
                    }
                    _slotEpochs[slot] = epoch;
                    _slotParents[slot] = mover;
                    int owner = _slotOwners[slot];
                    if (owner < 0)
                    {
                        ApplyPath(slot);
                        return true;
                    }
                    _itemQueue[tail++] = owner;
                }
            }
            return false;
        }

        private void ApplyPath(int slot)
        {
            while (slot >= 0)
            {
                int mover = _slotParents[slot];
                int vacated = _trialSlots[mover];
                _trialSlots[mover] = slot;
                _slotOwners[slot] = mover;
                slot = vacated;
            }
        }
    }
}
