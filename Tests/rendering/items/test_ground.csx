// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[]
    {
        "Steel", "WoodLog", "Gold", "Uranium", "Plasteel", "Silver", "Jade", "Chemfuel", "Cloth",
        "ComponentIndustrial", "ComponentSpacer", "Neutroamine", "MedicineIndustrial",
        "MedicineHerbal", "MedicineUltratech", "Chocolate", "RawPotatoes", "RawRice", "RawCorn",
        "Hay", "Synthread", "SmokeleafLeaves"
    }) scene.Add(name);
    await scene.Measure();
}
