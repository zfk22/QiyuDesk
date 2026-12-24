using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Qiyu
{
    static IEnumerable<DependencyObject> TextTree(DependencyObject node)
    {
        yield return node;
        for (int i = 0, n = VisualTreeHelper.GetChildrenCount(node); i < n; i++)
            foreach (var part in TextTree(VisualTreeHelper.GetChild(node, i)))
                yield return part;
    }

    // Draw the actual label and toolbar controls over mid-grey. A stray white
    // outline will produce pixels brighter than the flat test background.
    int BrightTextEdges(double scale, out int strokes)
    {
        const int w = 288, h = 104;
        var sample = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sample.Children.Add(Readable(T("项目文件夹   18", 15, ink, true)));
        sample.Children.Add(Readable(T("会议纪要  PPT  2026.docx", 12.5)));
        var row = Row();
        row.Children.Add(T("11:17   12月14日  周一    Codex", 13));
        // Apply toolbar styling and remove only the glass, leaving text intact.
        var header = Chrome(row);
        header.Child = null;
        sample.Children.Add(row);
        var ground = new Border { Width = w, Height = h, Child = sample, Padding = new Thickness(14, 0, 14, 0),
                                  Background = B("#889098"), Language = root.Language,
                                  UseLayoutRounding = true, SnapsToDevicePixels = true };
        TextElement.SetFontFamily(ground, FontFamily);
        TextOptions.SetTextFormattingMode(ground, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(ground, TextOptions.GetTextRenderingMode(root));
        ground.Measure(new Size(w, h));
        ground.Arrange(new Rect(0, 0, w, h));
        ground.UpdateLayout();
        var target = new RenderTargetBitmap((int)(w * scale), (int)(h * scale),
                                            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        target.Render(ground);
        var data = new byte[target.PixelWidth * target.PixelHeight * 4];
        target.CopyPixels(data, target.PixelWidth * 4, 0);
        strokes = 0;
        int fringe = 0;
        for (int i = 0; i < data.Length; i += 4)
        {
            if (data[i + 3] < 253)
                continue;
            if (data[i] > 154 || data[i + 1] > 146 || data[i + 2] > 138)
                fringe++;
            if (data[i + 1] < 84)
                strokes++;
        }
        return fringe;
    }
    void CheckTypeSurface(string state)
    {
        root.UpdateLayout();
        var children = TextTree(root).ToArray();
        var labels = children.OfType<FileLabel>().ToArray();
        Check(state + " uses one ink pass and no white effects",
              labels.Length > 0 &&
              labels.All(t => t.stroke == null && t.umbra == null && t.Effect == null) &&
              children.OfType<TextBlock>().All(t => t.Effect == null) &&
              children.OfType<TextBox>().All(t => t.Effect == null));
    }
    void CheckCaptionPixels()
    {
        bool original = cfg.readingLight;
        var plate = new FileRows { Rows = 1, Columns = 2, caption = surface.Caption };
        var content = new StackPanel();
        content.Children.Add(new Border { Height = 36 });
        content.Children.Add(new Border { Height = 32 });
        plate.Children.Add(new ActionTile { Opacity = 0, Child = content,
                                            VerticalAlignment = VerticalAlignment.Center });
        plate.Measure(new Size(320, 112));
        plate.Arrange(new Rect(0, 0, 320, 112));
        plate.UpdateLayout();
        Func<int, int, int> alpha = (x, y) =>
        {
            var bitmap = new RenderTargetBitmap(320, 112, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(plate);
            var pixel = new byte[4];
            bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return pixel[3];
        };
        cfg.readingLight = true;
        cfg.opacity = 33;
        Tint();
        var peak = alpha(80, 72);
        Check("contrast is local to populated rows and feathered at the edges",
              peak >= 15 && peak < 52 && alpha(80, 3) == 0 && alpha(224, 72) == 0 &&
              alpha(4, 72) < peak / 2 && surface.Header.Opacity == toolsSkin.Header.Opacity);
        cfg.opacity = 0;
        Tint();
        bool clear = alpha(80, 72) == 0 && surface.Header.Opacity == 0 && toolsSkin.Header.Opacity == 0;
        cfg.opacity = 100;
        Tint();
        Check("neither transparency endpoint leaves any local tint", clear && alpha(80, 72) == 0);
        cfg.opacity = 33;
        cfg.readingLight = false;
        Tint();
        Check("turning text backing off preserves the original material and icon contrast",
              alpha(80, 72) == 0 && surface.Header.Opacity == 0 && Math.Abs(surface.Body.Opacity - .33) < .001);
        cfg.readingLight = original;
        cfg.opacity = 27;
        Tint();
    }
    void CheckMistControl()
    {
        int mist = cfg.frost, opacity = cfg.opacity;
        bool legible = cfg.readingLight;
        Settings();
        Ready();
        foreach (int value in new[] { 12, 31, 54, 42 })
        {
            SetMist(value);
            int index = Array.IndexOf(mistLevels, value);
            Check("mist preset or custom level " + value + " leaves toolbar transparency alone",
                  cfg.opacity == opacity && cfg.frost == value && quickSlider.Value == 100 - opacity &&
                  mistSlider.Value == value && mistText.Text == value + "%" &&
                  mistTitle.Text.Contains("自定") == (index < 0) && mistPill.Opacity == (index < 0 ? 0 : 1) &&
                  (index < 0 || System.Windows.Automation.AutomationProperties.GetItemStatus(
                       mistChoices.Children[index]) == "已选中"));
        }
        ToggleReadingLight();
        FlushChanges();
        var saved = ReadConfig(file);
        Check("local text contrast has its own saved option",
              saved.readingLight != legible && saved.opacity == opacity && saved.frost == 42);
        SetMist(mist);
        ToggleReadingLight();
        FlushChanges();
        Check("legacy option defaults and manual mist level round trip",
              ReadConfig(file).readingLight == legible && ReadConfig(file).frost == mist);
        FocusMode(false);
        Ready();
    }
    void CheckDayType()
    {
        FinishTransition();
        var oldWidth = Width;
        var oldHeight = Height;
        bool day = cfg.light, small = cfg.compact;
        int opacity = cfg.opacity;
        var writes = writeCount;
        cfg.light = true;
        cfg.compact = false;
        cfg.opacity = 27;
        Width = 1536;
        Height = 804;
        FocusMode(false);
        Ready();
        results.Add("Light type " + TextOptions.GetTextRenderingMode(root) + " " + FontFamily.Source +
                    " " + root.Language.IetfLanguageTag + " shadows " +
                    (clock.Effect != null || date.Effect != null || shadow != null));
        Check("light UI uses grayscale text and the mixed Chinese and Latin typeface",
              TextOptions.GetTextRenderingMode(root) == TextRenderingMode.Grayscale &&
              FontFamily == LightTypeface && String.Equals(root.Language.IetfLanguageTag, "zh-CN", StringComparison.OrdinalIgnoreCase) &&
              clock.Effect == null && date.Effect == null && shadow == null);
        CheckTypeSurface("light desktop with toolbar, file labels and footer");
        CheckCaptionPixels();
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        {
            int inkPixels;
            int halo = BrightTextEdges(scale, out inkPixels);
            results.Add("Ink proof " + (int)(100 * scale) + "%: " + inkPixels +
                        " dark pixels, " + halo + " brighter than background");
            Check("glyph edges without a bright halo at " + (int)(100 * scale) + "%",
                  inkPixels > 200 && halo == 0);
        }
        var savedClock = clock;
        var savedSearch = search;
        double last = -1;
        bool linked = true;
        for (int i = 0; i <= 100; ++i)
        {
            cfg.opacity = i;
            Tint();
            double ratio = i / 100d;
            linked &= Math.Abs(surface.Body.Opacity - ratio) < .00001 &&
                      toolsSkin.Body.Opacity == surface.Body.Opacity &&
                      surface.Sheen.Opacity == toolsSkin.Sheen.Opacity && surface.Sheen.Opacity >= last &&
                      (i > 0 || surface.Sheen.Opacity == 0) && date.Effect == null &&
                      status.Opacity == 1 && savedClock == clock && savedSearch == search;
            last = surface.Sheen.Opacity;
        }
        Check("101 light opacity levels keep labels, toolbar, glass and footer in sync", linked);
        cfg.opacity = 27;
        Tint();
        foreach (var size in new[] { new Size(804, 570), new Size(1024, 660), new Size(1280, 700),
                                     new Size(1366, 728), new Size(1536, 804), new Size(1920, 1080) })
        {
            Width = size.Width;
            Height = size.Height;
            LayoutBoard();
            Ready();
            var tools = ((Grid)root.Children[0]).Children.OfType<FrameworkElement>()
                .Select(x => new Rect(x.TranslatePoint(new Point(), root), x.RenderSize)).ToArray();
            Check("light layout, title and search at " + size.Width + "x" + size.Height,
                  tools.Length == 3 && !tools[0].IntersectsWith(tools[1]) && !tools[0].IntersectsWith(tools[2]) &&
                  !tools[1].IntersectsWith(tools[2]) && views.Count == 6 &&
                  views.All(v => InsideWorkspace(v.frame, Workspace()) &&
                            ReadParts(v.card).title.ActualWidth > 12));
        }
        Width = 1536;
        Height = 804;
        LayoutBoard();
        Ready();
        ExpandSection(basics[1]);
        FinishTransition();
        Ready();
        CheckTypeSurface("light expanded list");
        ReturnFromSection();
        FinishTransition();
        SwitchAppearanceForCheck(true, true);
        CheckTypeSurface("light compact layout");
        SwitchAppearanceForCheck(true, false);
        search.Text = items.First().Display;
        Ready();
        CheckTypeSurface("light search results");
        search.Clear();
        Settings();
        Ready();
        CheckTypeSurface("light settings preview");
        FocusMode(false);
        SwitchAppearanceForCheck(false, false);
        CheckCaptionPixels();
        for (int i = 0; i < 10; ++i)
        {
            SwitchAppearanceForCheck(false, i % 2 == 0);
            var label = TextTree(body).OfType<FileLabel>().First();
            if (FontFamily != DarkTypeface || shadow == null || clock.Effect != shadow ||
                search.Effect != shadow || label.stroke == null || label.umbra == null ||
                TextOptions.GetTextRenderingMode(root) != TextRenderingMode.Auto)
                throw new InvalidOperationException("dark text styling lost");
            SwitchAppearanceForCheck(true, i % 2 == 0);
            if (TextTree(body).OfType<FileLabel>().Any(l => l.stroke != null || l.umbra != null) ||
                clock.Effect != null || search.Effect != null || FontFamily != LightTypeface)
                throw new InvalidOperationException("carried a dark shadow into light mode");
        }
        Check("20 theme changes keep both sets of typography independent without writing settings",
              writeCount == writes && !motionFault);
        Width = oldWidth;
        Height = oldHeight;
        cfg.opacity = opacity;
        SwitchAppearanceForCheck(day, small);
    }
    void SwitchAppearanceForCheck(bool day, bool small)
    {
        cfg.light = day;
        cfg.compact = small;
        LayoutBoard();
        Ready();
    }
}
