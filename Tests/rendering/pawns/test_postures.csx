// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (var posture in new[] { PawnPosture.LayingOnGroundNormal, PawnPosture.LayingOnGroundFaceUp })
        scene.AddGroup((x, z) =>
        {
            var pawn = scene.SpawnPawn(x, z);
            pawn.jobs.posture = posture;
            if (pawn.GetPosture() != posture) throw new Exception("Unexpected pawn posture");
            return new Thing[] { pawn };
        }, 6);
    await scene.Measure();
}
