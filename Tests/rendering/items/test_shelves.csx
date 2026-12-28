// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (var facing in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West })
        foreach (string second in new[] { "Steel", "WoodLog", "Gun_Revolver", "Novel" })
            scene.AddGroup((x, z) =>
            {
                scene.Spawn("ShelfSmall", x, z, stuff: "Steel", rotation: facing).SetFactionDirect(Faction.OfPlayer);
                return new[] { scene.Spawn("Steel", x, z), scene.Spawn(second, x, z),
                               scene.Spawn(second == "Steel" ? "Steel" : "Gold", x, z) };
            });
    await scene.Measure();
}
