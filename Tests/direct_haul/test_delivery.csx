#load "../fixtures/direct_haul.csx"

var h = await DirectHaulFixture.Build();
await h.Deliver();

Assert.Equal(DirectHaulFixture.Target, h.Steel.Position);
Assert.Equal(3, h.Steel.stackCount);
Assert.Equal(h.Steel, h.State.AllHeldThings.Single());
Assert.Empty(h.State.AllPendingThings);
Assert.Empty(h.State.PendingTargetCells);
