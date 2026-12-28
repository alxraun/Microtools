#load "../fixtures/direct_haul.csx"

var h = await DirectHaulFixture.Build();
Assert.Null(h.Work.JobOnThing(h.Pawn, h.Steel), "Unordered steel offered as work");
h.Order(DirectHaulFixture.Target);
var next = new IntVec3(4, 0, 5);
h.Order(next);

Assert.True(h.State.PendingTargetCells.Single() == next, "Stale pending destination");
Assert.True(h.Work.PotentialWorkThingsGlobal(h.Pawn).Single() == h.Steel, "Wrong work list");
var job = h.Work.JobOnThing(h.Pawn, h.Steel);
Assert.NotNull(job);
Assert.Equal(next, job.targetB.Cell);
Assert.Equal(3, job.count);
