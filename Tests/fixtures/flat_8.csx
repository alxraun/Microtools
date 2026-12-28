// parents: @.frostline/graph/s-testing.xml
#load "flat.csx"

static class Flat8
{
    public static Task<Flat> Build(bool reuseColonist = false) => Flat.Build(8, reuseColonist);
}
