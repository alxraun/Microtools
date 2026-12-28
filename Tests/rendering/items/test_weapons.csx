// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[]
    {
        "MeleeWeapon_Knife", "MeleeWeapon_Mace", "MeleeWeapon_LongSword", "MeleeWeapon_Spear"
    }) scene.Add(name, stuff: "Steel");
    foreach (string name in new[]
    {
        "Gun_Revolver", "Gun_Autopistol", "Gun_MachinePistol", "Gun_BoltActionRifle",
        "Gun_PumpShotgun", "Gun_ChainShotgun", "Gun_HeavySMG", "Gun_LMG", "Gun_AssaultRifle",
        "Gun_SniperRifle", "Gun_Minigun", "Gun_IncendiaryLauncher"
    }) scene.Add(name);
    await scene.Measure();
}
