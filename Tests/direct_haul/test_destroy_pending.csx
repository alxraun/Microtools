#load "../fixtures/direct_haul.csx"

var h = await DirectHaulFixture.Build();
h.Order(DirectHaulFixture.Target);
Assert.Contains(h.Steel, h.State.AllPendingThings);
h.Steel.Destroy();

Assert.True(!h.State.AllTrackedThings.Any(), "Destroyed steel still tracked");
Assert.True(!h.State.PendingTargetCells.Any(), "Destination still pending");
Assert.True(!h.Work.PotentialWorkThingsGlobal(h.Pawn).Any(), "Destroyed steel still offered as work");
