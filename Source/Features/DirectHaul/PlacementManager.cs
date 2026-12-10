using System.Collections.Generic;
using Verse;

namespace Microtools.Features.DirectHaul
{
    public readonly struct PlacementRequest(
        IReadOnlyList<Thing> thingsToPlace,
        Map map,
        IntVec3 focus1,
        IntVec3 focus2,
        IReadOnlyCollection<IntVec3> reservedCells
    )
    {
        public readonly IReadOnlyList<Thing> ThingsToPlace = thingsToPlace;
        public readonly Map Map = map;
        public readonly IntVec3 Focus1 = focus1;
        public readonly IntVec3 Focus2 = focus2;
        public readonly IReadOnlyCollection<IntVec3> ReservedCells = reservedCells;
    }

    public class PlacementManager(
        PlacementService placementService,
        ThingStateManager thingStateManager,
        State state,
        Input input
    )
    {
        // A tile changes only after the pointer has entered it by this margin.
        private const float DragCellMargin = 0.125f;

        private readonly PlacementService _placementService = placementService;
        private readonly ThingStateManager _thingStateManager = thingStateManager;
        private readonly State _state = state;
        private readonly Input _input = input;

        private static readonly System.Comparison<Thing> CompareThingIds =
            (a, b) => a.thingIDNumber.CompareTo(b.thingIDNumber);

        private readonly List<Thing> _untrackedSelectedThings = [];
        private HashSet<Thing> _selection = [];
        private HashSet<Thing> _lastSelection = [];

        private IntVec3 _lastFocus1;
        private IntVec3 _lastFocus2;
        private Map _lastMap;
        private bool _wasDragging;

        public void Update()
        {
            FillSelectionBuffers();
            bool sameContext = _lastMap == _state.CurrentMap && _lastSelection.SetEquals(_selection);
            if (_selection.Count == 0)
            {
                _state.GhostPlacements.Clear();
                Reset();
                return;
            }

            if (_input.IsDrag)
            {
                // Commit only the preview the player saw, provided its targets are still usable.
                if (!sameContext || !ArePreviewTargetsValid())
                {
                    _state.GhostPlacements.Clear();
                }
                Reset();
                return;
            }

            GetCurrentFocus(out var currentFocus1, out var currentFocus2);
            bool isDragging = _input.IsDragging;
            bool refreshPreview = sameContext && _wasDragging == isDragging
                && _lastFocus1 == currentFocus1 && _lastFocus2 == currentFocus2;
            if (refreshPreview && ArePreviewTargetsValid())
            {
                return;
            }

            _untrackedSelectedThings.Sort(CompareThingIds);
            var request = new PlacementRequest(
                _untrackedSelectedThings,
                _state.CurrentMap,
                currentFocus1,
                currentFocus2,
                _thingStateManager.PendingTargetCells
            );
            // Adding one item during an active preview can preserve previous targets.
            // Releasing the drag still requires an exact match to the last shown selection.
            bool extendsSelection = _wasDragging && _lastMap == _state.CurrentMap
                && _lastFocus2 == currentFocus2 && _selection.Count == _lastSelection.Count + 1
                && _lastSelection.IsSubsetOf(_selection);
            bool continuesPreview = isDragging && (sameContext || extendsSelection)
                && _lastFocus1 == currentFocus1 && (_wasDragging || _lastFocus2 == currentFocus1);
            var placements = _placementService.Calculate(
                request,
                continuesPreview || refreshPreview ? _state.GhostPlacements : null,
                repairSingleTarget: refreshPreview,
                spreadStraightRows: isDragging);
            ApplyPlacements(placements);

            _lastFocus1 = currentFocus1;
            _lastFocus2 = currentFocus2;
            _lastMap = _state.CurrentMap;
            _wasDragging = isDragging;
            (_selection, _lastSelection) = (_lastSelection, _selection);
        }

        public void Reset()
        {
            _lastFocus1 = IntVec3.Invalid;
            _lastFocus2 = IntVec3.Invalid;
            _lastMap = null;
            _lastSelection.Clear();
            _wasDragging = false;
        }

        private void FillSelectionBuffers()
        {
            _untrackedSelectedThings.Clear();
            _selection.Clear();
            foreach (var thing in _thingStateManager.UntrackedSelectedThings)
            {
                if (_selection.Add(thing))
                {
                    _untrackedSelectedThings.Add(thing);
                }
            }
        }

        private void GetCurrentFocus(out IntVec3 focus1, out IntVec3 focus2)
        {
            if (_input.IsDragging)
            {
                focus1 = _input.StartDragCell;
                var rawCell = _input.CurrentDragCell;
                var previousCell = _wasDragging && _lastMap == _state.CurrentMap && _lastFocus1 == focus1
                    ? _lastFocus2
                    : focus1;
                var mouse = Verse.UI.MouseMapPosition();
                focus2 = new IntVec3(
                    StabilizeAxis(rawCell.x, previousCell.x, mouse.x),
                    rawCell.y,
                    StabilizeAxis(rawCell.z, previousCell.z, mouse.z)
                );
                return;
            }

            focus1 = Verse.UI.MouseCell();
            focus2 = focus1;
        }

        private bool ArePreviewTargetsValid() => _placementService.AreTargetsValid(
            _state.CurrentMap, _thingStateManager.PendingTargetCells, _state.GhostPlacements);

        private static int StabilizeAxis(int raw, int previous, float position) =>
            position >= previous - DragCellMargin && position < previous + 1 + DragCellMargin
                ? previous
                : raw;

        private void ApplyPlacements(Dictionary<Thing, IntVec3> placements)
        {
            _state.GhostPlacements.Clear();
            if (placements.Count == 0)
            {
                return;
            }

            foreach (var placement in placements)
            {
                _state.GhostPlacements[placement.Key] = placement.Value;
            }
        }
    }
}
