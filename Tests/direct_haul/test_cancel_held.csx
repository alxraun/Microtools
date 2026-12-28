#load "../fixtures/direct_haul.csx"
using Microtools.Features.DirectHaul;

var h = await DirectHaulFixture.Build();
await h.Deliver();
h.Steel.GetGizmos().OfType<Command_CancelHeldStatus>().Single().action();

Assert.Empty(h.State.AllHeldThings);
Assert.Empty(h.State.AllTrackedThings);
Assert.True(h.Steel.Spawned && h.Steel.Position == DirectHaulFixture.Target, "Release moved steel");
