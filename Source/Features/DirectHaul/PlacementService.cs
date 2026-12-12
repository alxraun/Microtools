using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Microtools.Features.DirectHaul
{
    public class PlacementService
    {
        private readonly HashSet<IntVec3> _bfsVisitedCells = [];
        private readonly Queue<IntVec3> _bfsQueue = new();
        private readonly List<IntVec3> _bfsLayerBuffer = [];
        private readonly List<CellMetric> _bfsLayerMetricBuffer = [];
        private readonly Dictionary<IntVec3, bool> _baseValidCellCache = [];
        private readonly HashSet<IntVec3> _reservedSetOwned = [];
        private ISet<IntVec3> _reservedSetCache;
        private readonly List<IntVec3> _bfsSeedBuffer = [];
        private readonly List<CellLineMetric> _bfsLayerLineMetricBuffer = [];
        private readonly List<CellLineMetric> _resamplingBuffer = [];
        private readonly HashSet<IntVec3> _seedUniqueSet = [];
        private const int BfsMaxSearchDepth = 100;
        private static readonly IntVec3[] NeighborDirections = GenAdj.AdjacentCells;
        private const int MultiSourceMaxSeedCount = 2048;
        private const int SeedAdjustMaxRadius = 6;
        private const int ShortLineReplacementBudget = 12;
        private const int CompactCandidateBudget = 32_768;
        private const float CompactLineDistanceTolerance = 0.5f;
        private const float RetainedCellDistanceTolerance = 0.25f;
        private const float LineDistanceQuantizationScale = 1024f;
        private const float ProjectionQuantizationScale = 1_000_000f;
        private readonly List<IntVec3> _placementCells = [];
        private readonly HashSet<IntVec3> _previousShape = [];
        private readonly HashSet<IntVec3> _occupiedPreviewCells = [];

        private readonly struct CellMetric(IntVec3 cell, int dist2)
        {
            public readonly IntVec3 Cell = cell;
            public readonly int Dist2 = dist2;
        }

        private readonly struct CellLineMetric(
            IntVec3 cell,
            float dist2,
            int tiePrimary,
            int tieSecondary
        )
        {
            public readonly IntVec3 Cell = cell;
            public readonly float Dist2 = dist2;
            public readonly int TiePrimary = tiePrimary;
            public readonly int TieSecondary = tieSecondary;
        }

        private static readonly System.Comparison<CellLineMetric> CellLineMetricComparison =
            CompareCellLineMetrics;
        private static readonly System.Comparison<CellLineMetric> CellLineMetricProjectionComparison =
            CompareCellLineMetricsByProjection;

        private static readonly System.Comparison<CellMetric> CellMetricComparison =
            CompareCellMetrics;

        private static int CompareCellMetrics(CellMetric m1, CellMetric m2)
        {
            int c = m1.Dist2.CompareTo(m2.Dist2);
            if (c != 0)
            {
                return c;
            }
            int x = m1.Cell.x.CompareTo(m2.Cell.x);
            return x != 0 ? x : m1.Cell.z.CompareTo(m2.Cell.z);
        }

        private static int CompareCellLineMetrics(CellLineMetric m1, CellLineMetric m2)
        {
            int c = m1.Dist2.CompareTo(m2.Dist2);
            if (c != 0)
            {
                return c;
            }
            c = m1.TiePrimary.CompareTo(m2.TiePrimary);
            if (c != 0)
            {
                return c;
            }
            c = m1.TieSecondary.CompareTo(m2.TieSecondary);
            if (c != 0)
            {
                return c;
            }
            c = m1.Cell.x.CompareTo(m2.Cell.x);
            if (c != 0)
            {
                return c;
            }
            return m1.Cell.z.CompareTo(m2.Cell.z);
        }

        private static int CompareCellLineMetricsByProjection(CellLineMetric m1, CellLineMetric m2)
        {
            int c = m1.TiePrimary.CompareTo(m2.TiePrimary);
            if (c != 0)
            {
                return c;
            }
            c = m1.TieSecondary.CompareTo(m2.TieSecondary);
            if (c != 0)
            {
                return c;
            }
            c = m1.Cell.x.CompareTo(m2.Cell.x);
            if (c != 0)
            {
                return c;
            }
            return m1.Cell.z.CompareTo(m2.Cell.z);
        }

        public Dictionary<Thing, IntVec3> Calculate(PlacementRequest request) =>
            Calculate(request, null);

        internal Dictionary<Thing, IntVec3> Calculate(
            PlacementRequest request,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            bool repairSingleTarget = false
        )
        {
            if (!request.Focus2.IsValid
                || !IsCalculateInputValid(request.Focus1, request.Map, request.ThingsToPlace.Count))
            {
                return [];
            }
            PreparePerCallCaches(request);

            _previousShape.Clear();
            if (previous != null && previous.Count <= BottleneckLimit)
            {
                foreach (var cell in previous.Values)
                {
                    _previousShape.Add(cell);
                }
            }
            List<IntVec3> placementCells = CalculatePlacementCells(request);

            if (placementCells.Count > 0)
            {
                if (repairSingleTarget && TryRepairSingleTarget(request, previous, placementCells, out var repaired))
                {
                    return repaired;
                }
                return previous != null && previous.Count > 0
                    ? MatchPlacementCells(request.ThingsToPlace, placementCells, previous)
                    : MapThingsToPlacementCells(request.ThingsToPlace, placementCells);
            }
            return [];
        }

        private bool TryRepairSingleTarget(
            PlacementRequest request,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            List<IntVec3> available,
            out Dictionary<Thing, IntVec3> repaired
        )
        {
            repaired = null;
            if (previous == null || available.Count != request.ThingsToPlace.Count
                || (previous.Count != available.Count && previous.Count + 1 != available.Count))
            {
                return false;
            }

            Thing affected = null;
            var origin = IntVec3.Invalid;
            _occupiedPreviewCells.Clear();
            foreach (var pair in previous)
            {
                if (IsBaseCellValid(pair.Value, request.Map))
                {
                    _occupiedPreviewCells.Add(pair.Value);
                }
                else
                {
                    if (affected != null)
                    {
                        return false;
                    }
                    affected = pair.Key;
                    origin = pair.Value;
                }
            }
            // Extending the selection at rest must not resample all existing
            // assignments just because the ideal spacing changed by one item.
            if (previous.Count + 1 == available.Count)
            {
                if (affected != null)
                {
                    return false;
                }
                foreach (var thing in request.ThingsToPlace)
                {
                    if (!previous.ContainsKey(thing))
                    {
                        affected = thing;
                        break;
                    }
                }
            }
            if (affected == null)
            {
                return false;
            }
            var replacement = IntVec3.Invalid;
            long bestDistance = long.MaxValue;
            foreach (var cell in available)
            {
                if (_occupiedPreviewCells.Contains(cell))
                {
                    continue;
                }
                if (!origin.IsValid)
                {
                    replacement = cell;
                    break;
                }
                long distance = DistanceSquared(origin, cell);
                if (distance < bestDistance)
                {
                    replacement = cell;
                    bestDistance = distance;
                }
            }
            if (!replacement.IsValid)
            {
                return false;
            }

            repaired = new Dictionary<Thing, IntVec3>(previous) { [affected] = replacement };
            return true;
        }

        internal bool AreTargetsValid(
            Map map,
            IReadOnlyCollection<IntVec3> reserved,
            IReadOnlyDictionary<Thing, IntVec3> placements
        )
        {
            if (map == null)
            {
                return false;
            }
            _baseValidCellCache.Clear();
            _reservedSetCache = AdaptToSetOrCopy(reserved);
            foreach (var cell in placements.Values)
            {
                if (!IsBaseCellValid(cell, map))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsCalculateInputValid(IntVec3 focus, Map map, int requiredCount) =>
            map != null && requiredCount > 0 && focus.IsValid && focus.InBounds(map);

        private void PreparePerCallCaches(PlacementRequest request)
        {
            _baseValidCellCache.Clear();
            _reservedSetCache = AdaptToSetOrCopy(request.ReservedCells);
        }

        private ISet<IntVec3> AdaptToSetOrCopy(IReadOnlyCollection<IntVec3> source)
        {
            if (source == null)
            {
                return null;
            }
            if (source is ISet<IntVec3> set)
            {
                return set;
            }
            _reservedSetOwned.Clear();
            foreach (var c in source)
            {
                _reservedSetOwned.Add(c);
            }
            return _reservedSetOwned;
        }

        private List<IntVec3> CalculatePlacementCells(PlacementRequest request)
        {
            int required = request.ThingsToPlace.Count;
            var placementCells = _placementCells;
            placementCells.Clear();
            if (placementCells.Capacity < required)
            {
                placementCells.Capacity = required;
            }

            var anchor = request.Focus1;
            var grid = new LineGrid(anchor, request.Focus2);
            if (grid.SupportsRows(required) && TryBuildLineRows(request, grid))
            {
                return placementCells;
            }

            // Break distance ties in the same direction even on the way back.
            // A blocked start still uses the player's original anchor.
            if (grid.Span > 2 && request.Focus1.x > request.Focus2.x)
            {
                request = new PlacementRequest(request.ThingsToPlace, request.Map, request.Focus2,
                    request.Focus1, request.ReservedCells);
            }
            BuildSeedCells(request, grid);
            InitializeBfsSeeds(_bfsSeedBuffer, request.Map, anchor);

            if (_bfsQueue.Count == 0)
            {
                return placementCells;
            }

            int depth = 0;
            while (
                _bfsQueue.Count > 0 && placementCells.Count < required && depth < BfsMaxSearchDepth
            )
            {
                CollectBfsLayer(request.Map);
                SortLayerCellsByHeuristic(_bfsLayerBuffer, request, required - placementCells.Count);
                AddLayerCellsToResult(_bfsLayerBuffer, placementCells, required);
                depth++;
            }

            if (_previousShape.Count > 0 && placementCells.Count == _previousShape.Count)
            {
                RetainShortLineCells(request, placementCells);
            }
            return placementCells;
        }

        private void RetainShortLineCells(PlacementRequest request, List<IntVec3> cells)
        {
            int dx = System.Math.Abs(request.Focus2.x - request.Focus1.x);
            int dz = System.Math.Abs(request.Focus2.z - request.Focus1.z);
            if (dx + dz == 0 || dx + dz > 2 || dx != 0 && dz != 0)
            {
                return;
            }

            int newCount = 0;
            int lowX = int.MaxValue, lowZ = int.MaxValue;
            int highX = int.MinValue, highZ = int.MinValue;
            foreach (var cell in cells)
            {
                if (!_previousShape.Contains(cell)) newCount++;
                lowX = System.Math.Min(lowX, cell.x);
                highX = System.Math.Max(highX, cell.x);
                lowZ = System.Math.Min(lowZ, cell.z);
                highZ = System.Math.Max(highZ, cell.z);
            }

            if (newCount <= ShortLineReplacementBudget)
            {
                return;
            }
            Vector3 start = request.Focus1.ToVector3Shifted();
            Vector3 segment = request.Focus2.ToVector3Shifted() - start;
            float lengthSquared = Vector3.Dot(segment, segment);
            foreach (var oldCell in _previousShape)
            {
                if (oldCell.x < lowX || oldCell.x > highX || oldCell.z < lowZ || oldCell.z > highZ
                    || !_bfsVisitedCells.Contains(oldCell) || cells.Contains(oldCell)
                    || !IsBaseCellValid(oldCell, request.Map))
                {
                    continue;
                }

                float oldDistance = SquaredDistanceToSegment(oldCell, start, segment, lengthSquared);
                int replaceAt = -1;
                float farthest = 0;
                for (int i = 0; i < cells.Count; i++)
                {
                    if (_previousShape.Contains(cells[i])) continue;
                    float distance = SquaredDistanceToSegment(cells[i], start, segment, lengthSquared);
                    if (distance > farthest && System.Math.Sqrt(oldDistance) <= System.Math.Sqrt(distance) + CompactLineDistanceTolerance)
                    {
                        farthest = distance;
                        replaceAt = i;
                    }
                }
                if (replaceAt >= 0)
                {
                    cells[replaceAt] = oldCell;
                    if (--newCount <= ShortLineReplacementBudget)
                    {
                        return;
                    }
                }
            }
        }

        private static float SquaredDistanceToSegment(IntVec3 cell, Vector3 start, Vector3 segment, float lengthSquared)
        {
            Vector3 point = cell.ToVector3Shifted();
            float t = ComputeClampedProjectionT(point, start, segment, lengthSquared);
            return ComputeDistanceSquaredToPointProjection(point, start, segment, t);
        }

        private void BuildSeedCells(PlacementRequest request, LineGrid grid)
        {
            _bfsSeedBuffer.Clear();
            _seedUniqueSet.Clear();
            if (request.Focus1 == request.Focus2)
            {
                AddSeedIfUnique(request.Focus1);
                return;
            }

            int count = request.ThingsToPlace.Count;
            if (count <= grid.Span && grid.SupportsRows(count))
            {
                for (int i = 0; i < count; i++)
                {
                    int column = grid.Column(i, count);
                    AddSeedIfUnique(grid.At(column, 0));
                }
                return;
            }

            var lineCells = GenSight.BresenhamCellsBetween(request.Focus1, request.Focus2);
            BuildLineSeeds(lineCells, request.ThingsToPlace.Count);
        }

        private void AddSeedIfUnique(IntVec3 cell)
        {
            if (_seedUniqueSet.Add(cell))
            {
                _bfsSeedBuffer.Add(cell);
            }
        }

        private void BuildLineSeeds(List<IntVec3> lineCells, int desiredCount)
        {
            int available = lineCells.Count;
            int seedCount = Mathf.Clamp(
                Mathf.Min(desiredCount, available),
                2,
                MultiSourceMaxSeedCount
            );

            if (seedCount == available)
            {
                for (int i = 0; i < available; i++)
                {
                    AddSeedIfUnique(lineCells[i]);
                }
                return;
            }

            for (int i = 0; i < seedCount; i++)
            {
                float t = (i + 0.5f) / seedCount;
                int idx = Mathf.Clamp(Mathf.RoundToInt(t * (available - 1)), 0, available - 1);
                AddSeedIfUnique(lineCells[idx]);
            }
        }

        private void InitializeBfsSeeds(List<IntVec3> seeds, Map map, IntVec3 anchor)
        {
            _bfsVisitedCells.Clear();
            _bfsQueue.Clear();

            bool blockedAnchor = !IsValidBfsTraversalCell(anchor, map);
            if (blockedAnchor)
            {
                EnqueueNearestAnchorCells(anchor, map);
            }

            for (int i = 0; i < seeds.Count; i++)
            {
                IntVec3 seed = seeds[i];
                if (blockedAnchor && seed == anchor)
                {
                    continue;
                }
                IntVec3 enqueueCell = IsValidBfsTraversalCell(seed, map)
                    ? seed
                    : FindNearestTraversalCell(seed, map, anchor);

                if (enqueueCell.IsValid && _bfsVisitedCells.Add(enqueueCell))
                {
                    _bfsQueue.Enqueue(enqueueCell);
                }
            }
        }

        private void EnqueueNearestAnchorCells(IntVec3 anchor, Map map)
        {
            // A blocked start can have equally close walkable cells on both sides.
            // Seed them together so the first cursor step cannot introduce an entire side.
            int nearestDistance = int.MaxValue;
            int count = GenRadial.NumCellsInRadius(SeedAdjustMaxRadius);
            for (int i = 0; i < count; i++)
            {
                var offset = GenRadial.RadialPattern[i];
                int distance = offset.x * offset.x + offset.z * offset.z;
                if (distance > nearestDistance)
                {
                    break;
                }
                var cell = anchor + offset;
                if (IsValidBfsTraversalCell(cell, map) && _bfsVisitedCells.Add(cell))
                {
                    nearestDistance = distance;
                    _bfsQueue.Enqueue(cell);
                }
            }
        }

        private static IntVec3 FindNearestTraversalCell(IntVec3 center, Map map, IntVec3 anchor)
        {
            // When the cursor lands on a wall, prefer the anchor side in a distance tie.
            // An arbitrary tie can seed an entirely different region from one cursor step.
            var nearest = IntVec3.Invalid;
            int minDistance = int.MaxValue;
            int minAnchorDistance = int.MaxValue;
            int count = GenRadial.NumCellsInRadius(SeedAdjustMaxRadius);
            for (int i = 0; i < count; i++)
            {
                var offset = GenRadial.RadialPattern[i];
                int distance = offset.x * offset.x + offset.z * offset.z;
                if (distance > minDistance)
                {
                    break;
                }
                var cell = center + offset;
                if (!cell.InBounds(map) || !IsValidBfsTraversalCell(cell, map))
                {
                    continue;
                }
                int dx = cell.x - anchor.x;
                int dz = cell.z - anchor.z;
                int anchorDistance = dx * dx + dz * dz;
                if (distance < minDistance || anchorDistance < minAnchorDistance)
                {
                    minDistance = distance;
                    minAnchorDistance = anchorDistance;
                    nearest = cell;
                }
            }
            return nearest;
        }

        private void CollectBfsLayer(Map map)
        {
            _bfsLayerBuffer.Clear();
            int countInLayer = _bfsQueue.Count;
            if (_bfsLayerBuffer.Capacity < countInLayer)
            {
                _bfsLayerBuffer.Capacity = countInLayer;
            }

            for (int i = 0; i < countInLayer; i++)
            {
                IntVec3 currentCell = _bfsQueue.Dequeue();

                if (IsBaseCellValid(currentCell, map))
                {
                    _bfsLayerBuffer.Add(currentCell);
                }

                for (int d = 0; d < NeighborDirections.Length; d++)
                {
                    var neighbor = currentCell + NeighborDirections[d];
                    TryEnqueueWalkableNeighbor(neighbor, map);
                }
            }
        }

        private void SortLayerCellsByHeuristic(
            List<IntVec3> layerCells,
            PlacementRequest request,
            int take
        )
        {
            if (request.Focus1 == request.Focus2)
            {
                SortLayerCellsByDistanceCached(layerCells, request.Focus1);
                return;
            }
            SortLayerCellsByDistanceToSegment(layerCells, request.Focus1, request.Focus2, take);
        }

        private void SortLayerCellsByDistanceToSegment(
            List<IntVec3> layerCells,
            IntVec3 aCell,
            IntVec3 bCell,
            int take
        )
        {
            int count = layerCells.Count;
            PrepareBuffer(_bfsLayerLineMetricBuffer, count);

            bool isHorizontal = aCell.z == bCell.z;
            bool isVertical = aCell.x == bCell.x;

            Vector3 a = aCell.ToVector3Shifted();
            Vector3 b = bCell.ToVector3Shifted();
            Vector3 ab = b - a;
            float ab2 = Vector3.Dot(ab, ab);

            for (int i = 0; i < count; i++)
            {
                var cell = layerCells[i];
                Vector3 p = cell.ToVector3Shifted();

                float t = ComputeClampedProjectionT(p, a, ab, ab2);
                float d2 = QuantizeLineDistance(
                    ComputeDistanceSquaredToPointProjection(p, a, ab, t)
                );

                int tiePrimary;
                int tieSecondary;
                if (isHorizontal)
                {
                    tiePrimary = cell.x;
                    tieSecondary = cell.z;
                }
                else if (isVertical)
                {
                    tiePrimary = cell.z;
                    tieSecondary = cell.x;
                }
                else
                {
                    int tFixed = Mathf.RoundToInt(t * ProjectionQuantizationScale);
                    int centerBiasFixed = Mathf.RoundToInt(
                        Mathf.Abs(t - 0.5f) * ProjectionQuantizationScale
                    );
                    tiePrimary = tFixed;
                    tieSecondary = centerBiasFixed;
                }

                _bfsLayerLineMetricBuffer.Add(
                    new CellLineMetric(cell, d2, tiePrimary, tieSecondary)
                );
            }

            _bfsLayerLineMetricBuffer.Sort(CellLineMetricComparison);

            if (take > 0 && take < count && (isHorizontal || isVertical))
            {
                ResampleSortedLayerForStraightLine(
                    layerCells,
                    take,
                    isHorizontal,
                    isHorizontal ? aCell.z : aCell.x
                );
                return;
            }
            if (!isHorizontal && !isVertical)
            {
                CopySortedBufferToResultOrderedByProjection(layerCells, take);
                return;
            }

            CopySortedBufferToResult(layerCells);
        }

        private void ResampleSortedLayerForStraightLine(
            List<IntVec3> layerCells,
            int take,
            bool isHorizontal,
            int axisValue
        )
        {
            int count = _bfsLayerLineMetricBuffer.Count;
            PrepareBuffer(layerCells, take);

            int centralCount = 0;
            while (
                centralCount < count
                && _bfsLayerLineMetricBuffer[centralCount].Dist2 == 0f
                && (
                    isHorizontal
                        ? _bfsLayerLineMetricBuffer[centralCount].Cell.z == axisValue
                        : _bfsLayerLineMetricBuffer[centralCount].Cell.x == axisValue
                )
            )
            {
                centralCount++;
            }

            if (centralCount >= take && centralCount > 0)
            {
                float stepCentral = (float)(centralCount - 1) / Mathf.Max(1, take - 1);
                for (int i = 0; i < take; i++)
                {
                    int idx = Mathf.Clamp(Mathf.RoundToInt(i * stepCentral), 0, centralCount - 1);
                    layerCells.Add(_bfsLayerLineMetricBuffer[idx].Cell);
                }
                return;
            }

            if (_placementCells.Count > 0 && (long)count * take <= CompactCandidateBudget)
            {
                // Expand the current rectangle by the least area that can hold
                // the rest of this layer, with line distance breaking ties.
                AddCompactCells(layerCells, take);
                return;
            }

            // Off-axis cells are sorted by distance, not by position along the line.
            // Sampling across that list would deliberately select some of the farthest cells.
            for (int i = 0; i < take; i++)
            {
                layerCells.Add(_bfsLayerLineMetricBuffer[i].Cell);
            }
        }

        // One column per step along the major axis, including both endpoints.
        // Canonicalizing the segment makes the raster independent of drag direction.
        private readonly struct LineGrid
        {
            private readonly bool _horizontal;
            private readonly IntVec3 _start;
            private readonly int _rise;
            public readonly int Span;

            public LineGrid(IntVec3 a, IntVec3 b)
            {
                int dx = b.x - a.x, dz = b.z - a.z;
                _horizontal = System.Math.Abs(dx) >= System.Math.Abs(dz);
                if ((_horizontal ? dx : dz) < 0)
                {
                    (a, b) = (b, a);
                }
                _start = a;
                Span = _horizontal ? b.x - a.x : b.z - a.z;
                _rise = _horizontal ? b.z - a.z : b.x - a.x;
            }

            public bool IsStraight => _rise == 0;

            // For a steep or very short diagonal, distance from the segment
            // is a better model than rows offset along a single map axis.
            public bool SupportsRows(int count) =>
                Span > 2 && Span < MultiSourceMaxSeedCount
                && (IsStraight || (2 * System.Math.Abs(_rise) <= Span && Span * Span >= count));

            public int Column(int index, int count)
            {
                if (count > Span + 1)
                {
                    return index - (count - Span - 1) / 2;
                }
                return count == 1 ? Span / 2 : (index * Span + (count - 1) / 2) / (count - 1);
            }

            public IntVec3 At(int column, int row)
            {
                int step = System.Math.Clamp(column, 0, Span);
                int offset = (step * System.Math.Abs(_rise) + Span / 2) / Span;
                int across = row + (_rise < 0 ? -offset : offset);
                return _horizontal
                    ? new IntVec3(_start.x + column, _start.y, _start.z + across)
                    : new IntVec3(_start.x + across, _start.y, _start.z + column);
            }
        }

        private readonly HashSet<IntVec3> _lineCandidates = [];
        private readonly List<int> _negativeRow = [];
        private readonly List<int> _positiveRow = [];

        private bool TryBuildLineRows(PlacementRequest request, LineGrid grid)
        {
            int required = request.ThingsToPlace.Count;
            int length = grid.Span + 1;
            // A short, wide brush needs end caps. Allow a little extra length
            // before adding a whole pair of rows for just a few remaining items.
            int radius = 0;
            while ((long)(2 * radius + 1) * (length + 2 * System.Math.Max(2, radius + 1)) < required)
            {
                radius++;
            }
            int height = 2 * radius + 1;
            int width = System.Math.Max(length + 2 * System.Math.Max(0, radius - 1),
                (required + height - 1) / height);

            // Give each inner row its full width before dividing the
            // remainder. An odd remainder gives one side one extra item.
            AddIdealRow(grid, 0, System.Math.Min(required, width));
            for (int row = 1; _placementCells.Count < required; row++)
            {
                int take = System.Math.Min(required - _placementCells.Count, 2 * width);
                AddIdealRow(grid, -row, (take + 1) / 2);
                AddIdealRow(grid, row, take / 2);
            }

            int blocked = 0;
            int hole = -1;
            for (int i = 0; i < _placementCells.Count; i++)
            {
                if (!IsBaseCellValid(_placementCells[i], request.Map))
                {
                    hole = i;
                    if (++blocked == 2)
                    {
                        break;
                    }
                }
            }
            if (blocked == 0)
            {
                return true;
            }

            // Sparse strokes need separate seeds. For a broken diagonal,
            // distance to the segment handles walls better than row offsets.
            if (required < length || (!grid.IsStraight && blocked > 1))
            {
                _placementCells.Clear();
                return false;
            }
            FitRowsToMap(request, grid, width, radius, blocked == 1 ? hole : -1);
            return true;
        }

        private void FitRowsToMap(PlacementRequest request, LineGrid grid, int width, int radius, int hole)
        {
            int required = request.ThingsToPlace.Count;
            int length = grid.Span + 1;
            int left = (width - length) / 2;
            int right = width - length - left;
            _bfsSeedBuffer.Clear();
            for (int column = 0; column < length; column++)
            {
                _bfsSeedBuffer.Add(grid.At(column, 0));
            }
            InitializeBfsSeeds(_bfsSeedBuffer, request.Map, request.Focus1);

            // Reachability limits the candidates. It never decides which side
            // of the line gets the remaining items or in which order they appear.
            _lineCandidates.Clear();
            int depth = 0;
            int minDepth = System.Math.Max(radius, right);
            while (_bfsQueue.Count > 0 && depth < BfsMaxSearchDepth
                && (depth <= minDepth || _lineCandidates.Count < required))
            {
                CollectBfsLayer(request.Map);
                _lineCandidates.UnionWith(_bfsLayerBuffer);
                depth++;
            }

            if (hole >= 0 && TryFillHole(hole))
            {
                return;
            }

            _placementCells.Clear();
            CollectRow(grid, 0, left, right, _negativeRow);
            PlaceRow(grid, 0, _negativeRow, System.Math.Min(required, _negativeRow.Count));
            for (int row = 1; row < depth && _placementCells.Count < required; row++)
            {
                CollectRow(grid, -row, left, right, _negativeRow);
                CollectRow(grid, row, left, right, _positiveRow);
                int remaining = required - _placementCells.Count;
                int take = System.Math.Min(remaining, _negativeRow.Count + _positiveRow.Count);
                int negative = System.Math.Clamp((take + 1) / 2,
                    System.Math.Max(0, take - _positiveRow.Count), _negativeRow.Count);
                PlaceRow(grid, -row, _negativeRow, negative);
                PlaceRow(grid, row, _positiveRow, take - negative);
            }

            if (_placementCells.Count < required)
            {
                // A narrow corridor or map boundary may leave room only past
                // the end caps. Use the nearest remaining reachable cells.
                _bfsLayerBuffer.Clear();
                _bfsLayerBuffer.AddRange(_lineCandidates);
                SortLayerCellsByDistanceToSegment(_bfsLayerBuffer, request.Focus1, request.Focus2, 0);
                AddLayerCellsToResult(_bfsLayerBuffer, _placementCells, required);
            }
        }

        private void AddIdealRow(LineGrid grid, int row, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _placementCells.Add(grid.At(grid.Column(i, count), row));
            }
        }

        private bool TryFillHole(int index)
        {
            if (_lineCandidates.Count < _placementCells.Count)
            {
                return false;
            }
            for (int i = 0; i < _placementCells.Count; i++)
            {
                if (i != index && !_lineCandidates.Contains(_placementCells[i]))
                {
                    return false;
                }
            }

            var hole = _placementCells[index];
            _lineCandidates.ExceptWith(_placementCells);
            var best = IntVec3.Invalid;
            long nearest = long.MaxValue;
            foreach (var candidate in _lineCandidates)
            {
                long distance = DistanceSquared(hole, candidate);
                if (distance < nearest)
                {
                    best = candidate;
                    nearest = distance;
                }
            }
            _placementCells[index] = best;
            return true;
        }

        private void CollectRow(LineGrid grid, int row, int left, int right, List<int> columns)
        {
            columns.Clear();
            for (int column = -left; column <= grid.Span + right; column++)
            {
                if (_lineCandidates.Contains(grid.At(column, row)))
                {
                    columns.Add(column);
                }
            }
        }

        private void PlaceRow(LineGrid grid, int row, List<int> columns, int count)
        {
            // Match equally spaced ideals to distinct legal columns. Keep enough
            // columns for the rest of the row, even across a run of blocked cells.
            int next = 0;
            for (int i = 0; i < count; i++)
            {
                int ideal = grid.Column(i, count);
                int last = columns.Count - (count - i);
                while (next < last && System.Math.Abs(columns[next + 1] - ideal) < System.Math.Abs(columns[next] - ideal))
                {
                    next++;
                }
                var cell = grid.At(columns[next++], row);
                _placementCells.Add(cell);
                _lineCandidates.Remove(cell);
            }
        }

        private void AddCompactCells(List<IntVec3> layerCells, int take)
        {
            int lowX = int.MaxValue, lowZ = int.MaxValue;
            int highX = int.MinValue, highZ = int.MinValue;
            foreach (var cell in _placementCells)
            {
                lowX = System.Math.Min(lowX, cell.x);
                highX = System.Math.Max(highX, cell.x);
                lowZ = System.Math.Min(lowZ, cell.z);
                highZ = System.Math.Max(highZ, cell.z);
            }
            _resamplingBuffer.Clear();
            _resamplingBuffer.AddRange(_bfsLayerLineMetricBuffer);
            for (int i = 0; i < take; i++)
            {
                int best = i;
                int bestArea = int.MaxValue;
                double distanceLimit = _bfsLayerLineMetricBuffer[i].Dist2;
                double limit = System.Math.Pow(System.Math.Sqrt(distanceLimit / LineDistanceQuantizationScale) + CompactLineDistanceTolerance, 2)
                    * LineDistanceQuantizationScale;
                for (int j = i; j < _resamplingBuffer.Count; j++)
                {
                    var candidate = _resamplingBuffer[j];
                    if (candidate.Dist2 > limit) continue;
                    var cell = candidate.Cell;
                    int width = System.Math.Max(highX, cell.x) - System.Math.Min(lowX, cell.x) + 1;
                    int height = System.Math.Max(highZ, cell.z) - System.Math.Min(lowZ, cell.z) + 1;
                    int area = width * height;
                    bool retained = _previousShape.Contains(cell);
                    bool bestRetained = _previousShape.Contains(_resamplingBuffer[best].Cell);
                    if (area < bestArea || area == bestArea
                        && (retained && !bestRetained
                            || retained == bestRetained && candidate.Dist2 < _resamplingBuffer[best].Dist2))
                    {
                        best = j;
                        bestArea = area;
                    }
                }
                var chosen = _resamplingBuffer[best].Cell;
                (_resamplingBuffer[i], _resamplingBuffer[best]) = (_resamplingBuffer[best], _resamplingBuffer[i]);
                layerCells.Add(chosen);
                lowX = System.Math.Min(lowX, chosen.x);
                highX = System.Math.Max(highX, chosen.x);
                lowZ = System.Math.Min(lowZ, chosen.z);
                highZ = System.Math.Max(highZ, chosen.z);
            }

            // Reuse equivalent cells inside the selected footprint.
            int areaLimit = (highX - lowX + 1) * (highZ - lowZ + 1);
            for (int i = 0; i < take; i++)
            {
                var chosen = _resamplingBuffer[i];
                if (_previousShape.Contains(chosen.Cell)) continue;
                double retentionLimit = System.Math.Pow(
                    System.Math.Sqrt(chosen.Dist2 / LineDistanceQuantizationScale) + RetainedCellDistanceTolerance, 2)
                    * LineDistanceQuantizationScale;
                for (int j = take; j < _resamplingBuffer.Count; j++)
                {
                    var candidate = _resamplingBuffer[j];
                    var cell = candidate.Cell;
                    int candidateLowX = System.Math.Min(lowX, cell.x);
                    int candidateHighX = System.Math.Max(highX, cell.x);
                    int candidateLowZ = System.Math.Min(lowZ, cell.z);
                    int candidateHighZ = System.Math.Max(highZ, cell.z);
                    if ((candidateHighX - candidateLowX + 1) * (candidateHighZ - candidateLowZ + 1) > areaLimit
                        || !_previousShape.Contains(cell) || candidate.Dist2 > retentionLimit)
                    {
                        continue;
                    }
                    (_resamplingBuffer[i], _resamplingBuffer[j]) = (candidate, chosen);
                    layerCells[i] = cell;
                    lowX = candidateLowX;
                    highX = candidateHighX;
                    lowZ = candidateLowZ;
                    highZ = candidateHighZ;
                    break;
                }
            }
        }

        private void CopySortedBufferToResult(List<IntVec3> layerCells)
        {
            int count = _bfsLayerLineMetricBuffer.Count;
            PrepareBuffer(layerCells, count);
            for (int i = 0; i < count; i++)
            {
                layerCells.Add(_bfsLayerLineMetricBuffer[i].Cell);
            }
        }

        private void CopySortedBufferToResultOrderedByProjection(List<IntVec3> layerCells, int take)
        {
            int count = _bfsLayerLineMetricBuffer.Count;
            int copyCount = take > 0 && take < count ? take : count;

            var temp = _resamplingBuffer;
            PrepareBuffer(temp, copyCount);
            for (int i = 0; i < copyCount; i++)
            {
                temp.Add(_bfsLayerLineMetricBuffer[i]);
            }

            temp.Sort(CellLineMetricProjectionComparison);

            PrepareBuffer(layerCells, copyCount);
            for (int i = 0; i < copyCount; i++)
            {
                layerCells.Add(temp[i].Cell);
            }
        }

        private static float ComputeClampedProjectionT(
            Vector3 point,
            Vector3 segmentStart,
            Vector3 segmentVector,
            float segmentVectorLengthSquared
        )
        {
            if (segmentVectorLengthSquared <= 1e-6f)
            {
                return 0f;
            }
            float t = Vector3.Dot(point - segmentStart, segmentVector) / segmentVectorLengthSquared;
            return Mathf.Clamp01(t);
        }

        private static float ComputeDistanceSquaredToPointProjection(
            Vector3 point,
            Vector3 segmentStart,
            Vector3 segmentVector,
            float t
        )
        {
            Vector3 projection = segmentStart + segmentVector * t;
            return (point - projection).sqrMagnitude;
        }

        private static float QuantizeLineDistance(float distanceSquared)
        {
            return Mathf.Round(distanceSquared * LineDistanceQuantizationScale);
        }

        private void TryEnqueueWalkableNeighbor(IntVec3 cell, Map map)
        {
            if (
                cell.InBounds(map)
                && _bfsVisitedCells.Add(cell)
                && IsValidBfsTraversalCell(cell, map)
            )
            {
                _bfsQueue.Enqueue(cell);
            }
        }

        private bool IsBaseCellValid(IntVec3 cell, Map map)
        {
            if (_baseValidCellCache.TryGetValue(cell, out var valid))
            {
                return valid;
            }

            bool isValid = CheckCellValidity(cell, map);
            _baseValidCellCache[cell] = isValid;
            return isValid;
        }

        private bool CheckCellValidity(IntVec3 cell, Map map)
        {
            return IsInBoundsAndAccessible(cell, map)
                && !cell.InNoZoneEdgeArea(map)
                && !IsReserved(cell)
                && IsStandable(cell, map)
                && !HasEdifice(cell, map)
                && !IsUnreachableEdgeCell(cell, map)
                && !HasHaulPlaceBlocker(cell, map);
        }

        private static bool IsInBoundsAndAccessible(IntVec3 cell, Map map) =>
            cell.InBounds(map) && !cell.Fogged(map) && !cell.ContainsStaticFire(map);

        private bool IsReserved(IntVec3 cell) =>
            _reservedSetCache != null && _reservedSetCache.Contains(cell);

        private static bool IsStandable(IntVec3 cell, Map map) => cell.Standable(map);

        private static bool HasEdifice(IntVec3 cell, Map map) => map.edificeGrid[cell] != null;

        private static bool IsUnreachableEdgeCell(IntVec3 cell, Map map) =>
            cell.OnEdge(map)
            && !map.reachability.CanReachMapEdge(cell, TraverseParms.For(TraverseMode.PassDoors));

        private static bool HasHaulPlaceBlocker(IntVec3 cell, Map map) =>
            GenPlace.HaulPlaceBlockerIn(null, cell, map, checkBlueprintsAndFrames: true) != null;

        private void SortLayerCellsByDistanceCached(List<IntVec3> layerCells, IntVec3 center)
        {
            int count = layerCells.Count;
            PrepareBuffer(_bfsLayerMetricBuffer, count);

            int cx = center.x;
            int cz = center.z;
            for (int i = 0; i < count; i++)
            {
                var cell = layerCells[i];
                int dx = cell.x - cx;
                int dz = cell.z - cz;
                int d2 = dx * dx + dz * dz;
                _bfsLayerMetricBuffer.Add(new CellMetric(cell, d2));
            }
            _bfsLayerMetricBuffer.Sort(CellMetricComparison);
            CopySortedMetricBufferToResult(layerCells);
        }

        private void CopySortedMetricBufferToResult(List<IntVec3> layerCells)
        {
            int count = _bfsLayerMetricBuffer.Count;
            PrepareBuffer(layerCells, count);
            for (int i = 0; i < _bfsLayerMetricBuffer.Count; i++)
            {
                layerCells.Add(_bfsLayerMetricBuffer[i].Cell);
            }
        }

        private static void PrepareBuffer<T>(List<T> buffer, int requiredCapacity)
        {
            buffer.Clear();
            if (buffer.Capacity < requiredCapacity)
            {
                buffer.Capacity = requiredCapacity;
            }
        }

        private static void AddLayerCellsToResult(
            List<IntVec3> layerCells,
            List<IntVec3> placementCells,
            int requiredCount
        )
        {
            int take = requiredCount - placementCells.Count;
            if (take <= 0)
            {
                return;
            }
            int count = layerCells.Count;
            if (take > count)
            {
                take = count;
            }
            for (int i = 0; i < take; i++)
            {
                placementCells.Add(layerCells[i]);
            }
        }

        private static bool IsValidBfsTraversalCell(IntVec3 cell, Map map)
        {
            return cell.InBounds(map)
                && !cell.InNoZoneEdgeArea(map)
                && cell.Standable(map)
                && map.edificeGrid[cell] == null;
        }

        private static Dictionary<Thing, IntVec3> MapThingsToPlacementCells(
            IReadOnlyList<Thing> things,
            IReadOnlyList<IntVec3> cells
        )
        {
            if (things == null || cells == null)
            {
                return [];
            }
            int count = Mathf.Min(things.Count, cells.Count);
            var dict = new Dictionary<Thing, IntVec3>(count);
            for (int i = 0; i < count; i++)
            {
                var thing = things[i];
                if (thing != null)
                {
                    dict[thing] = cells[i];
                }
            }
            return dict;
        }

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
            bool full = cells.Count == things.Count && previous.Count == things.Count;
            if (full && cells.Count <= NearbyLimit && cells.Count - result.Count >= 2
                && TryMatchNearby(things, cells, previous, result))
            {
                return result;
            }
            bool useBottleneck = full && things.Count <= BottleneckLimit;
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

        private const int NearbyLimit = 1024;
        private const int BottleneckLimit = 256;
        private const int BottleneckEdgeBudget = 1_048_576;
        private readonly Dictionary<IntVec3, int> _targetIndices = [];
        private long[] _edgeCosts = [];
        private int[] _eligibleSlots = [];
        private readonly int[] _eligibleSlotCounts = new int[NearbyLimit];
        private readonly int[] _currentSlots = new int[BottleneckLimit];
        private readonly int[] _trialSlots = new int[NearbyLimit];
        private readonly int[] _slotOwners = new int[NearbyLimit];
        private readonly int[] _slotParents = new int[NearbyLimit];
        private readonly int[] _slotEpochs = new int[NearbyLimit];
        private readonly int[] _itemQueue = new int[NearbyLimit];
        private readonly long[] _minSlotCosts = new long[BottleneckLimit];

        // A change in row density can displace dozens of items even for a
        // one-tile drag. Build the local edges once, instead of re-searching the
        // same occupied cells or building a dense distance matrix per frame.
        private bool TryMatchNearby(
            IReadOnlyList<Thing> things,
            IReadOnlyList<IntVec3> cells,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned
        )
        {
            int count = cells.Count;
            // Larger selections have no dense fallback. Start with the
            // same two-tile bound, then expand only when necessary.
            if (TryMatchWithinRadius(things, cells, previous, assigned, 2))
            {
                return true;
            }
            return count > BottleneckLimit && TryMatchWithinRadius(things, cells, previous, assigned, 6);
        }

        private bool TryMatchWithinRadius(
            IReadOnlyList<Thing> things,
            IReadOnlyList<IntVec3> cells,
            IReadOnlyDictionary<Thing, IntVec3> previous,
            Dictionary<Thing, IntVec3> assigned,
            int radius
        )
        {
            int count = cells.Count;
            int stride = GenRadial.NumCellsInRadius(radius);
            if (_eligibleSlots.Length < count * stride)
            {
                _eligibleSlots = new int[count * stride];
            }
            _targetIndices.Clear();
            for (int i = 0; i < count; i++)
            {
                _targetIndices.Add(cells[i], i);
            }
            System.Array.Fill(_slotOwners, -1, 0, count);
            System.Array.Fill(_trialSlots, -1, 0, count);
            for (int item = 0; item < count; item++)
            {
                if (!previous.TryGetValue(things[item], out var origin))
                {
                    return false;
                }
                int eligible = 0;
                for (int i = 0; i < stride; i++)
                {
                    if (_targetIndices.TryGetValue(origin + GenRadial.RadialPattern[i], out int slot))
                    {
                        _eligibleSlots[item * stride + eligible++] = slot;
                        if (cells[slot] == origin)
                        {
                            _trialSlots[item] = slot;
                            _slotOwners[slot] = item;
                        }
                    }
                }
                if (eligible == 0)
                {
                    return false;
                }
                _eligibleSlotCounts[item] = eligible;
            }
            int budget = BottleneckEdgeBudget;
            if (!CompleteMatching(count, stride, ref budget))
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                assigned[things[i]] = cells[_trialSlots[i]];
            }
            return true;
        }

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
                currentMaximum = System.Math.Max(currentMaximum, DistanceSquared(origin, assigned[thing]));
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
                double acceptableRadius = System.Math.Sqrt(lower) + 1;
                long threshold = System.Math.Min(currentMaximum - 1, (long)(acceptableRadius * acceptableRadius));
                // Never skip a feasible three-tile solution while increasing the radius.
                if (lower <= 9)
                {
                    threshold = System.Math.Min(threshold, 9);
                }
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
            System.Array.Fill(_minSlotCosts, long.MaxValue, 0, count);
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
                    nearest = System.Math.Min(nearest, cost);
                    _minSlotCosts[slot] = System.Math.Min(_minSlotCosts[slot], cost);
                }
                lower = System.Math.Max(lower, nearest);
            }
            for (int slot = 0; slot < count; slot++)
            {
                lower = System.Math.Max(lower, _minSlotCosts[slot]);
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
            System.Array.Fill(_slotOwners, -1, 0, count);
            System.Array.Fill(_trialSlots, -1, 0, count);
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
            return CompleteMatching(count, count, ref remaining);
        }

        private bool CompleteMatching(int count, int stride, ref int remaining)
        {
            System.Array.Clear(_slotEpochs, 0, count);
            for (int item = 0; item < count; item++)
            {
                if (_trialSlots[item] < 0 && !FindPath(item, stride, ref remaining))
                {
                    return false;
                }
            }
            return true;
        }

        private bool FindPath(int start, int stride, ref int remaining)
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
                int row = mover * stride;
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
