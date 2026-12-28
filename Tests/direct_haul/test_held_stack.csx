#load "../fixtures/direct_haul.csx"
using Microtools.Features.DirectHaul;

var h = await DirectHaulFixture.Build();
await h.Deliver();
var other = RwhThings.Spawn(ThingDefOf.Steel, DirectHaulFixture.Source);

Assert.False(h.Steel.TryAbsorbStack(other, true), "Held stack absorbed loose steel");
Assert.True(h.Steel.stackCount == 3 && other.Spawned, "Stack contents changed");
h.Steel.GetGizmos().OfType<Command_CancelHeldStatus>().Single().action();
Assert.True(h.Steel.TryAbsorbStack(other, true) && h.Steel.stackCount == 4, "Released stack cannot merge");
