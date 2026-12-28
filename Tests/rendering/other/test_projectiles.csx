// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[] { "Bullet_Revolver", "Bullet_AssaultRifle" })
        scene.AddGroup((x, z) =>
        {
            var shot = (Projectile)scene.Spawn(name, x, z);
            var target = new LocalTargetInfo(new IntVec3(x + 3, 0, z + 2));
            shot.Launch(null, target, target, ProjectileHitFlags.All);
            return new Thing[] { shot };
        });
    await scene.Measure();
}
