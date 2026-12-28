#load "../fixtures/direct_haul.csx"
using Microtools.Features.DirectHaul;

var h = await DirectHaulFixture.Build();
h.Order(DirectHaulFixture.Target);
Assert.Equal(DirectHaulStatus.Pending, h.State.GetStatus(h.Steel));
h.Steel.GetGizmos().OfType<Command_CancelPendingStatus>().Single().action();

Assert.Empty(h.State.AllTrackedThings);
Assert.Empty(h.State.PendingTargetCells);
Assert.Null(h.Work.JobOnThing(h.Pawn, h.Steel), "Cancelled job still available");
