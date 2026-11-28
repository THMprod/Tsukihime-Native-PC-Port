using Tsuki.Engine.Contracts;
using Tsuki.Engine.Game;
using Tsuki.Engine.Stage;

namespace Tsuki.Tests.Synthetic.Game;

/// <summary>The picture look-ahead (package K8) and the commit at the end of a frame (issue #16, v0.1.12).</summary>
public sealed class LookAheadFrameEndTests
{
    private const string Kid = "240,136,1000,255,50,,CC";

    [Fact]
    public void TheLookAheadNamesAPictureThatAFrameEndShowsBeforeTheLayerChangesAgain()
    {
        // the picture look-ahead names the pictures the next commits will show: a frame end (a wait or a message) commits as well as a _FADS, so IMG0001,
        // shown on layer 3 during the _WTTM and replaced by IMG0002 before the next _FADS, has to be named too
        var rig = new GameRig().Script($"_STCC(-1);_FADS(1,0,0);_WKST(F1,eq,1);_WTTM(1000,1);_STCH(3,IMG0001,{Kid});_WTTM(100,1);_STCH(3,IMG0002,{Kid});_FADS(1,0,0);_END_();");
        GameHost host = rig.Build();
        host.NewGame(100);
        host.Stage.Layouts = new FullScreen();                         // after NewGame, which sets up the stage
        rig.Run(h => h.F(1) == 1, 20);
        var hints = new List<TextureRef>();
        host.LookAhead(hints);
        Assert.Contains(TextureRef.ForPictureTile(0, 1, 0, 0), hints);
        Assert.Contains(TextureRef.ForPictureTile(0, 2, 0, 0), hints);
    }

    [Fact]
    public void AGradeAfterAFrameEndNamesThePictureAgainWithTheGradeTheFadsWillShow()
    {
        // the frame end names IMG0001 plain and forgets it; the _STEC after it changes the grade the _FADS commits, so the graded tiles must be named too
        // (the shape of 14_01B_02_CIEL14B_3B around 0x16BEA)
        var rig = new GameRig().Script($"_STCC(-1);_FADS(1,0,0);_WKST(F1,eq,1);_WTTM(1000,1);_STCH(6,IMG0001,{Kid});_WTTM(50,1);_STEC(6,1,0x381515);_FADS(0,100,0);_END_();");
        GameHost host = rig.Build();
        host.NewGame(100);
        host.Stage.Layouts = new FullScreen();
        rig.Run(h => h.F(1) == 1, 20);
        var hints = new List<TextureRef>();
        host.LookAhead(hints);
        int graded = GradeKeys.Intern(ColourGrade.From(1, 0, 0, 0x381515, host.Stage.Scene.ColourMode));
        Assert.NotEqual(0, graded);
        Assert.Contains(TextureRef.ForPictureTile(0, 1, 0, 0), hints);
        Assert.Contains(TextureRef.ForPictureTile(0, 1, 0, graded), hints);
    }

    private sealed class FullScreen : IPictureLayoutSource
    {
        public PictureLayout? Get(int pic, int language) =>
            new(1920, 1080, [new PictureFileLayout(0, pic, 0, 0, [new TileQuad(0, 0, 0, 1920, 1080, 0, 0, 1, 1)])]);
    }
}
