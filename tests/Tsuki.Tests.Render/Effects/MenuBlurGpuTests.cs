using Tsuki.Engine.Contracts;
using Tsuki.Render.Compositor;
using Tsuki.Render.Textures;
using Tsuki.Tests.Render.Compositor;
using Tsuki.Tests.Render.Smoke;
using Tsuki.Ui;

namespace Tsuki.Tests.Render.Effects;

/// <summary>The blurred backdrop of the system menu and the backlog (package K16) on the GPU.</summary>
[Collection(SdlCollection.Name)]
public sealed class MenuBlurGpuTests
{
    private const int W = 1920;
    private const int H = 1080;

    [Fact]
    public void TheMenuBlurCoversTheWholeSceneWhateverAlphaTheFrameIsLeftWith()
    {
        // v0.1.12: a rule wipe leaves its mask in the frame's alpha (compositing.md 7.4: RT.alpha := f; 4.2, the alpha is a mask channel, not coverage),
        // and a menu opened during the wipe keeps that frame under it. The blur must not weight itself by that alpha: here the left half of a striped
        // scene has alpha 0 and must come out as evenly blurred as the right half
        using GlContext ctx = GlContext.CreateHidden();
        using var compositor = new GpuCompositor(ctx.Device.Gl, W, H);
        using var cache = new TextureCache(ctx.Device.Gl);
        byte[] scene = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                int i = ((y * W) + x) * 4;
                byte v = (byte)((x / 2) % 2 == 0 ? 0 : 255);         // stripes 2 px wide: a blur of several pixels turns them grey
                (scene[i], scene[i + 1], scene[i + 2], scene[i + 3]) = (v, v, v, (byte)(x < W / 2 ? 0 : 255));
            }
        }

        compositor.Load(compositor.Frame, scene);
        var list = new DisplayList();
        list.Reset(0);
        UiMenuBlur.Append(list, 1f);
        list.Seal();
        new DisplayListExecutor(compositor, cache).Execute(list);
        byte[] frame = compositor.Read(compositor.Frame);

        foreach (int x in new[] { 400, 401, 402, 403, 1400, 1401, 1402, 1403 })
        {
            int r = frame[((540 * W) + x) * 4];
            Assert.True(r is >= 96 and <= 160, $"pixel ({x}, 540) is {r}: the stripes are not blurred there");
        }
    }
}
