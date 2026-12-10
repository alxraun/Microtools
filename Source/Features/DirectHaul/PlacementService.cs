using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Microtools.Features.DirectHaul
{
    public partial class PlacementService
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
        private readonly Dictionary<int, int> _straightRowAvailability = [];
        private readonly Dictionary<int, int> _straightRowSelection = [];
        private readonly Dictionary<int, int> _straightRowPosition = [];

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
            bool repairSingleTarget = false,
            bool spreadStraightRows = false
        )
        {
            if (!IsCalculateInputValid(request.Focus1, request.Map, request.ThingsToPlace.Count))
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
            List<IntVec3> placementCells = CalculatePlacementCells(request, spreadStraightRows);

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
            if (previous == null || previous.Count != request.ThingsToPlace.Count || previous.Count != available.Count)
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

        private List<IntVec3> CalculatePlacementCells(PlacementRequest request, bool spreadStraightRows)
        {
            int required = request.ThingsToPlace.Count;
            var placementCells = _placementCells;
            placementCells.Clear();
            if (placementCells.Capacity < required)
            {
                placementCells.Capacity = required;
            }

            BuildSeedCells(request);
            InitializeBfsSeeds(_bfsSeedBuffer, request.Map, request.Focus1);

            if (_bfsQueue.Count == 0)
            {
                return placementCells;
            }

            int depth = 0;
            while (
                _bfsQueue.Count > 0 && placementCells.Count < required && depth < BfsMaxSearchDepth
            )
            {
                ProcessBfsLayer(placementCells, request, spreadStraightRows);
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

        private void BuildSeedCells(PlacementRequest request)
        {
            _bfsSeedBuffer.Clear();
            _seedUniqueSet.Clear();
            if (request.Focus1 == request.Focus2)
            {
                AddSeedIfUnique(request.Focus1);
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

        private void ProcessBfsLayer(
            List<IntVec3> placementCells, PlacementRequest request, bool spreadStraightRows
        )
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

                if (IsCellValidForPlacement(currentCell, request, null))
                {
                    _bfsLayerBuffer.Add(currentCell);
                }

                for (int d = 0; d < NeighborDirections.Length; d++)
                {
                    var neighbor = currentCell + NeighborDirections[d];
                    TryEnqueueWalkableNeighbor(neighbor, request.Map);
                }
            }

            int take = request.ThingsToPlace.Count - placementCells.Count;
            bool spreadLastLayer = spreadStraightRows && take < _bfsLayerBuffer.Count;
            SortLayerCellsByHeuristic(_bfsLayerBuffer, request, take);
            bool horizontal = request.Focus1.z == request.Focus2.z;
            bool vertical = request.Focus1.x == request.Focus2.x;
            if (spreadLastLayer && horizontal != vertical)
            {
                SpreadStraightRows(_bfsLayerBuffer, request.Focus1, request.Focus2, horizontal, take);
            }
            AddLayerCellsToResult(_bfsLayerBuffer, placementCells, request.ThingsToPlace.Count);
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

        private void SpreadStraightRows(
            List<IntVec3> layerCells,
            IntVec3 start,
            IntVec3 end,
            bool horizontal,
            int take
        )
        {
            int low = System.Math.Min(horizontal ? start.x : start.z, horizontal ? end.x : end.z);
            int high = System.Math.Max(horizontal ? start.x : start.z, horizontal ? end.x : end.z);
            int span = high - low;
            if (span <= 2)
            {
                return;
            }

            int axis = horizontal ? start.z : start.x;
            // A full traversable row in the last BFS layer can be redistributed
            // without altering the center, the thickness, or distance to the line.
            int centerCount = 0;
            foreach (var cell in _placementCells)
            {
                int along = horizontal ? cell.x : cell.z;
                int across = horizontal ? cell.z : cell.x;
                if (across == axis && along >= low && along <= high)
                {
                    centerCount++;
                }
            }
            if (centerCount != span + 1)
            {
                return;
            }

            _straightRowAvailability.Clear();
            _straightRowSelection.Clear();
            _straightRowPosition.Clear();
            foreach (var metric in _bfsLayerLineMetricBuffer)
            {
                if (metric.TiePrimary >= low && metric.TiePrimary <= high)
                {
                    int across = metric.TieSecondary;
                    _straightRowAvailability.TryGetValue(across, out int available);
                    _straightRowAvailability[across] = available + 1;
                }
            }
            for (int i = 0; i < take; i++)
            {
                var cell = layerCells[i];
                int along = horizontal ? cell.x : cell.z;
                int across = horizontal ? cell.z : cell.x;
                if (along >= low && along <= high
                    && _straightRowAvailability.TryGetValue(across, out int available)
                    && available == span + 1)
                {
                    _straightRowSelection.TryGetValue(across, out int selected);
                    _straightRowSelection[across] = selected + 1;
                }
            }

            for (int i = 0; i < take; i++)
            {
                var cell = layerCells[i];
                int along = horizontal ? cell.x : cell.z;
                int across = horizontal ? cell.z : cell.x;
                if (along < low || along > high
                    || !_straightRowSelection.TryGetValue(across, out int selected) || selected == span + 1)
                {
                    continue;
                }

                _straightRowPosition.TryGetValue(across, out int position);
                _straightRowPosition[across] = position + 1;
                int target = selected == 1
                    ? low + span / 2
                    : low + Mathf.RoundToInt((float)span * position / (selected - 1));
                layerCells[i] = horizontal ? new IntVec3(target, cell.y, across) : new IntVec3(across, cell.y, target);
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

        private bool IsCellValidForPlacement(
            IntVec3 cell,
            PlacementRequest request,
            ISet<IntVec3> takenCells
        )
        {
            if (!IsBaseCellValid(cell, request.Map))
            {
                return false;
            }
            if (takenCells != null && takenCells.Contains(cell))
            {
                return false;
            }
            return true;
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
    }
}
