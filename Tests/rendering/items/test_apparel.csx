// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[]
    {
        "Apparel_Parka", "Apparel_Pants", "Apparel_BasicShirt", "Apparel_CollarShirt",
        "Apparel_Duster", "Apparel_Jacket", "Apparel_CowboyHat", "Apparel_BowlerHat",
        "Apparel_Tuque"
    }) scene.Add(name, stuff: "Cloth");
    foreach (string name in new[]
    {
        "Apparel_FlakVest", "Apparel_FlakPants", "Apparel_FlakJacket", "Apparel_PowerArmor",
        "Apparel_ArmorRecon", "Apparel_PowerArmorHelmet", "Apparel_ShieldBelt"
    }) scene.Add(name);
    await scene.Measure();
}
