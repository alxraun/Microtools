#load "../fixtures/direct_haul.csx"

var h = await DirectHaulFixture.Build();
var blocker = RwhThings.Spawn("WoodLog", DirectHaulFixture.Target);
await h.Deliver();

Assert.True(blocker.Spawned && blocker.Position == DirectHaulFixture.Target, "Displaced wood");
Assert.True(h.Steel.Position.AdjacentTo8Way(DirectHaulFixture.Target), $"Expected adjacent drop, got {h.Steel.Position}");
