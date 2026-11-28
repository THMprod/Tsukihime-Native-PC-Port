using Tsuki.Engine.Contracts;
using Tsuki.Engine.Game;
using Tsuki.Engine.Stage;

namespace Tsuki.Tests.Synthetic.Game;

/// <summary>
/// Issue #16 (v0.1.12): the commit of the staged scene after the frame's statements. <c>_STCH</c> and <c>_SCH2</c> on a layer 0..39 set F997 (0x99AE1,
/// 0x98246), and so does <c>_STCC</c> for a layer up to 39, negatives included, or none (0x82DCF, 0x82E31); after Script_Step, Adv_Update commits through
/// 0x7DD10(0, 0) and clears F997 (0xA1DB2, 0xA1DCC; the next-scene loop 0xA133A). A <c>_FADS</c> of the frame clears it after its own commit (0x816AC)
/// and before its kind-1 record (0x816D7). <c>_FANX</c> stays a no-op (the v01.01 ScriptStep never dispatches it). Every commit marks the pictures it
/// shows as seen (0x7E0F1). So the PS4 shows a picture put on the stage when its frame ends: scene 300's tram fades in and Ciel's slices come one by one.
/// </summary>
public sealed class StageCommitRuleTests
{
    private const string Kid = "240,136,1000,255,50,,CC";

    // layer 3 committed with IMG0001 at z 50 by a _FADS, so that a later frame can stage a change that is not a picture
    private const string Committed3 = $"_STCC(-1);_STCH(3,IMG0001,{Kid});_FADS(1,0,0);";

    [Fact]
    public void AStchOnALayerUpTo39CommitsTheStagedSceneWhenItsFrameEnds()
    {
        var rig = new GameRig().Script($"_STCC(-1);_FADS(1,0,0);_STCH(3,IMG0002,{Kid});_WKST(F1,eq,1);_WTTM(1000,1);_END_();");
        GameHost host = rig.Build();
        host.NewGame(100);
        rig.Run(h => h.F(1) == 1, 20);
        Assert.Equal(2, host.Stage.Committed[3].Pic);                 // IMG0002, committed before the wait: it shows while the script waits
        Assert.True(host.SystemData.IsPictureSeen(2));
        Assert.Equal(1, host.Stage.TransitionKind);                    // instant: the PS4's 0x7DD10(0, 0) ends before its draw (see below)
        Assert.Equal(0UL, host.Wait.Bits & WaitBits.Fads);              // no _FADS wait
        Assert.Equal(0, host.F(997));
    }

    [Fact]
    public void ASch2CommitsTheStagedSceneWhenItsFrameEnds()
    {
        var rig = new GameRig().Script($"{Committed3}_SCH2(3,IMG0003,,,,,,,CC);_WKST(F1,eq,1);_WTTM(1000,1);_END_();");
        GameHost host = rig.Build();
        host.NewGame(100);
        rig.Run(h => h.F(1) == 1, 20);
        Assert.Equal(3, host.Stage.Committed[3].Pic);
        Assert.True(host.SystemData.IsPictureSeen(3));
    }

    [Theory]
    [InlineData("_STCC(5);", true)]
    [InlineData("_STCC(39);", true)]
    [InlineData("_STCC(-2);", true)]                                // every layer
    [InlineData("_STCC();", true)]                                  // no layer: layer 0
    [InlineData("_STCC(40);", false)]
    [InlineData("_STCH(40,IMG0002," + Kid + ");", false)]
    [InlineData("_STCH(-1,IMG0002," + Kid + ");", false)]
    [InlineData("_FANX(1,0,0);", false)]                            // a no-op, as in the v01.01 engine
    public void OnlyAPictureOrAClearOfALayerUpTo39CommitsAStagedChange(string statement, bool commits)
    {
        // a staged change that is not a picture (layer 3's z, 50 -> 7000) is committed only when the frame also sets F997
        var rig = new GameRig().Script($"{Committed3}_STCP(3,7000);{statement}_WKST(F1,eq,1);_WTTM(1000,1);_END_();");
        GameHost host = rig.Build();
        host.NewGame(100);
        rig.Run(h => h.F(1) == 1, 20);
        if (statement == "_STCC(-2);")
        {
            Assert.Equal(-1, host.Stage.Committed[3].Pic);            // cleared, and committed cleared
            return;
        }

        Assert.Equal(commits ? 7000 : 50, (int)host.Stage.Committed[3].ZOrder);
        Assert.Equal(0, host.F(997));
    }

    [Fact]
    public void TheCommitFrameShowsTheNewPictureNotThePreviousFrame()
    {
        // the PS4 commits through 0x7DD10(0, 0) and its same-frame progress update (0x69578..0x695DB) ends that 0 ms transition before the draw, which runs
        // only while progress > 0 (0x67861): the frame of the commit shows the new picture. The port starts a transition after its advance, so a type-0
        // commit drew the captured previous frame over the new picture once (and, after a load, the Load screen); the commit is instant instead
        var rig = new GameRig().Script($"_STCC(-1);_FADS(1,0,0);_WKST(F1,eq,1);_WTTM(100,1);_STCH(3,IMG0002,{Kid});_WKST(F2,eq,1);_WTTM(1000,1);_END_();");
        GameHost host = rig.Build();
        host.NewGame(100);
        host.Stage.Layouts = new FullScreen();                         // after NewGame, which sets up the stage: pictures are drawn as tiles
        rig.Run(h => h.F(1) == 1, 20);
        var list = new DisplayList();
        for (int i = 0; i < 20 && host.F(2) != 1; i++)
        {
            list.Reset(i);
            host.Step(default, list);
        }

        Assert.Equal(1, host.F(2));                                     // this frame ran the _STCH and committed after it
        DrawCmd[] cmds = list.Commands.ToArray();
        Assert.Contains(cmds, c => c.Kind == DrawKind.TexturedQuad && c.Texture.Kind == TextureKind.PictureTile && c.Texture.B == 2);
        Assert.DoesNotContain(cmds, c => c.Kind == DrawKind.TexturedQuad && c.Texture.Kind == TextureKind.Capture);
    }

    [Fact]
    public void AFadsOfTheSameFrameKeepsItsOwnTransition()
    {
        var rig = new GameRig().Script($"_STCC(-1);_FADS(1,0,0);_STCH(3,IMG0002,{Kid});_STCC(5);_FADS(0,500,0);_WKST(F1,eq,1);_WTTM(1000,1);_END_();");
        GameHost host = rig.Build();
        host.NewGame(100);
        rig.Run(h => h.Stage.TransitionKind == 0 && h.Stage.TransitionActive, 20);
        for (int i = 0; i < 10; i++)
        {
            host.Step(default);
        }

        Assert.True(host.Stage.TransitionActive);                      // 500 ms = 30 frames: the cross-fade still runs after 10, not replaced by a 0 ms commit
        Assert.Equal(0, host.F(997));
    }

    [Fact]
    public void TheCommitAddsNoHistoryRecordAndAFadsRecordsF997Cleared()
    {
        // frame B: _STCH sets F997, the _WTTM commit point records it still set (it is cleared only after Script_Step) and the after-frame commit records
        // nothing (one kind 9 in all); frame C: _STCC sets F997 again and the _FADS clears it before its kind-1 record. (Which kind-1 records the frames
        // open is the port's F991 rule, not this change's, and is not pinned here)
        GameHost? host = null;
        var sink = new RecordingSink(() => host!.F(997));
        var rig = new GameRig().Script($"_STCC(-1);_FADS(1,0,0);_STCH(3,IMG0002,{Kid});_WTTM(100,1);_STCH(4,IMG0003,{Kid});_STCC(9);_FADS(1,0,0);_END_();");
        host = rig.Build();
        host.Sink = sink;
        host.NewGame(100);
        rig.Run(h => h.Phase == GamePhase.Ended, 60);
        Assert.Equal((HistoryKind.LayerCommit, 1), Assert.Single(sink.Pushes, p => p.Kind == HistoryKind.LayerCommit));
        Assert.Equal((HistoryKind.LayerBatchStart, 0), sink.Pushes[^1]);
        Assert.Equal(2, host.Stage.Committed[3].Pic);
        Assert.Equal(3, host.Stage.Committed[4].Pic);
    }

    private sealed class FullScreen : IPictureLayoutSource
    {
        public PictureLayout? Get(int pic, int language) =>
            new(1920, 1080, [new PictureFileLayout(0, pic, 0, 0, [new TileQuad(0, 0, 0, 1920, 1080, 0, 0, 1, 1)])]);
    }

    private sealed class RecordingSink(Func<int> f997) : IHistorySink
    {
        public List<(HistoryKind Kind, int F997)> Pushes { get; } = [];

        public void Push(HistoryKind kind, ScriptPosition position, ScriptPosition resume) => Pushes.Add((kind, f997()));

        public void SceneStackPush()
        {
        }

        public void AutoSave()
        {
        }

        public void SetMessageText(ReadOnlySpan<byte> text)
        {
        }

        public void OnSceneJump(int fromScript, int toSceneId)
        {
        }

        public void OnScriptEnd(EndReason reason)
        {
        }

        public void OnChoiceTaken(int choiceId, int option)
        {
        }

        public void OnMessageShown()
        {
        }

        public void OnVoiceStarted(int voiceId, short character, sbyte speakerRow)
        {
        }

        public void UpdateStaging()
        {
        }
    }
}
