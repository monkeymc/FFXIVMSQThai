using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FfxivMsqThai.Services;

namespace FfxivMsqThai.Windows;

/// <summary>
/// Writes the Thai into the game's own dialogue and choice windows, in the place, color and alignment of the English.
/// </summary>
public sealed class MsqOverlayWindow : Window, IDisposable
{
    // At the default size this puts lines as far apart as the game's own, so three fit in its box.
    private const float LineHeight = 28f / 36f;
    // A line too long for the box is written smaller, down to this.
    private const float Smallest = 0.4f;
    private const float ShrinkStep = 0.02f;
    // The arrow that asks for the next line touches the right end of the last line's place.
    private const float ArrowRoom = 8f;

    // In translations but not in the Thai font; the game's font has them.
    private static readonly ushort[] GameGlyphs = "♪△▼◎～".Order().SelectMany(c => new ushort[] { c, c }).Append((ushort)0).ToArray();

    private static readonly Vector2[] EdgeOffsets =
        [new(-1, -1), new(0, -1), new(1, -1), new(-1, 0), new(1, 0), new(-1, 1), new(0, 1), new(1, 1)];

    private readonly PluginConfig _config;
    private readonly GameTextBox _gameBox;
    private readonly IUiBuilder _ui;
    private readonly IFontHandle _thaiFont;

    private List<(TextBox Box, string[] Words)> _boxes = [];
    private float _builtSize;

    public MsqOverlayWindow(TalkHook talkHook, IAddonLifecycle addonLifecycle, IDalamudPluginInterface pi, PluginConfig config)
        : base("##msq-th-overlay",
            ImGuiWindowFlags.NoDecoration       |
            ImGuiWindowFlags.NoBackground       |
            ImGuiWindowFlags.NoMove             |
            ImGuiWindowFlags.NoSavedSettings    |
            ImGuiWindowFlags.NoFocusOnAppearing |
            ImGuiWindowFlags.NoNav              |
            ImGuiWindowFlags.NoInputs)
    {
        _config   = config;
        _ui       = pi.UiBuilder;

        var fontPath = System.IO.Path.Combine(pi.AssemblyLocation.Directory!.FullName, "THSarabunNew-Bold.ttf");
        _builtSize = config.FontSize;
        _thaiFont = _ui.FontAtlas.NewDelegateFontHandle(e =>
            e.OnPreBuild(tk =>
            {
                tk.Font = tk.AddFontFromFile(fontPath, new SafeFontConfig { SizePx = _builtSize });
                // The Thai font's letters are about half as high as its line, the game's font's about three quarters.
                tk.AddGameGlyphs(new GameFontStyle(GameFontFamily.Axis, _builtSize * 2f / 3f), GameGlyphs, tk.Font);
            }));

        // Until the font is ready the English stays.
        _gameBox = new GameTextBox(addonLifecycle, (addon, english) => _thaiFont.Available ? talkHook.ThaiFor(addon, english) : []);
        ForceMainWindow = true;
        IsOpen = true;
    }

    public void Dispose()
    {
        _gameBox.Dispose();
        _thaiFont.Dispose();
    }

    public override void PreOpenCheck()
    {
        // The game counts from the corner of its window, ImGui may count from the corner of the desktop.
        var corner = ImGui.GetMainViewport().Pos;
        _boxes = _gameBox.Take().Select(drawn => (drawn.Box with { Position = drawn.Box.Position + corner }, drawn.Words)).ToList();
    }

    public override bool DrawConditions() => _boxes.Count > 0 && _thaiFont.Available;

    public override void PreDraw()
    {
        // Any of them will do: what is drawn is not cut off at the edge of this window.
        var box = _boxes[0].Box;
        ImGui.SetNextWindowPos(box.Position);
        ImGui.SetNextWindowSize(box.Size);

        // Letters are only sharp at the size they were made for.
        var size = MathF.Round(_config.FontSize * box.Scale);
        if (size == _builtSize) return;
        _builtSize = size;
        _ui.FontAtlas.BuildFontsAsync();
    }

    public override void Draw()
    {
        using var font = _thaiFont.Push();
        // Not cut off at the edge of the box: a mark on the first line may stand above it.
        var screen = ImGui.GetMainViewport();
        ImGui.PushClipRect(screen.Pos, screen.Pos + screen.Size, false);

        foreach (var (box, words) in _boxes)
        {
            var (lines, size, lineHeight) = Fit(box, words);
            var top = box.Position.Y + (box.Size.Y - lines.Count * lineHeight) * box.Down + (lineHeight - size) / 2f;
            for (var i = 0; i < lines.Count; i++)
            {
                var (text, width) = lines[i];
                var at = new Vector2(box.Position.X + (box.Size.X - width) * box.Across, top + i * lineHeight);
                Write(text, new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), size, box);
            }
        }

        ImGui.PopClipRect();
    }

    /// <summary>Lines at the player's size, or at the largest size below it that fits the game's box.</summary>
    private (List<(string Text, float Width)> Lines, float Size, float LineHeight) Fit(TextBox box, string[] words)
    {
        var fontSize = ImGui.GetFontSize();
        var widths = words.Select(w => ImGui.CalcTextSize(w).X / fontSize).ToArray();
        var room = box.Size.X - ArrowRoom * box.Scale;
        for (var shrink = 1f; ; shrink -= ShrinkStep)
        {
            var size = _config.FontSize * box.Scale * shrink;
            var lineHeight = size * LineHeight;
            var ends = ThaiShaper.Wrap(widths, room / size);
            var lines = ends.Select((end, i) =>
            {
                var text = string.Concat(words[(i == 0 ? 0 : ends[i - 1])..end]).TrimEnd();
                return (Text: text, Width: ImGui.CalcTextSize(text).X / fontSize * size);
            }).ToList();

            var fits = lines.Count * lineHeight <= box.Size.Y && lines.All(l => l.Width <= room);
            if (fits || shrink <= Smallest) return (lines, size, lineHeight);
        }
    }

    private static void Write(string text, Vector2 at, float size, TextBox box)
    {
        var (draw, font) = (ImGui.GetWindowDrawList(), ImGui.GetFont());
        if (box.EdgeColor >> 24 != 0)
        {
            foreach (var offset in EdgeOffsets)
                draw.AddText(font, size, at + offset * box.Scale, box.EdgeColor, text);
        }
        draw.AddText(font, size, at, box.TextColor, text);
    }
}
