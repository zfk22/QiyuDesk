using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Qiyu
{
    void ClickGuide(string name)
    {
        var button = GuidePart<Button>(name);
        if (!button.IsVisible || !button.IsEnabled)
            throw new InvalidOperationException("Unavailable guide action " + name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        root.UpdateLayout();
    }

    bool GuideKey(UIElement target, Key key, RoutedEvent route)
    {
        var input = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this),
                                     Environment.TickCount, key) { RoutedEvent = route };
        target.RaiseEvent(input);
        root.UpdateLayout();
        return input.Handled;
    }

    // Capture only the actual guide. Desktop contents and paths never enter these images.
    void GuideShot(string name)
    {
        root.UpdateLayout();
        Pump(380);
        root.UpdateLayout();
        var target = (FrameworkElement)guideFrame.Child;
        var bounds = new Rect(target.RenderSize);
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            dc.DrawRectangle(new VisualBrush(target) { Stretch = Stretch.Fill }, null, bounds);
        const double scale = 1.5;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width * scale),
                                             (int)Math.Ceiling(bounds.Height * scale),
                                             96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bitmap));
        using (var f = File.Create(name + ".png")) enc.Save(f);
    }

    void CheckFirstRun()
    {
        dir = Path.Combine(dir, "guide-" + Guid.NewGuid().ToString("N"));
        LoadConfig();
        Check("new profile waits for a choice", NeedsGuide(cfg) && !cfg.initialized);
        Scan();
        LoadConfig();
        Check("first scan and interrupted launch preserve onboarding", NeedsGuide(cfg) && cfg.initialized);
        int start = writeCount;
        BeginGuide(false);
        Check("guide replaces toolbar, sections, dock and search", guideStep == 0 && root.Children.Count == 1 &&
              root.Children[0] == guideFrame && views.Count == 0 && search == null && dock == null);
        ChooseGuideDesktop();
        Check("opening the guide cannot enable desktop mode", !cfg.autoDesk && !activeDesk && helper == null);
        GuideShot("guide-1");
        Check("first page offers Next only", TextTree(guidePage).OfType<Button>().Where(b => b.IsVisible)
              .Select(b => b.Name).SequenceEqual(new[] { "Next" }));
        SetGuideStep(2);
        FinishGuide();
        Check("cannot jump ahead or finish the first page", GuideOpen && guideStep == 0 && NeedsGuide(cfg));
        Check("first Escape keeps onboarding pending", GuideKey(guidePage, Key.Escape, Keyboard.PreviewKeyDownEvent) &&
              GuideOpen && guideStep == 0 && NeedsGuide(cfg) && GuidePart<TextBlock>("Hint").IsVisible);
        Settings();
        Check("tray settings cannot bypass the first page", GuideOpen && guideStep == 0 && !setup &&
              writeCount == start && NeedsGuide(ReadConfig(file)));
        Check("keyboard page edges do not skip steps", GuideKey(guidePage, Key.Left, Keyboard.PreviewKeyDownEvent) &&
              guideStep == 0 && GuideKey(guidePage, Key.Right, Keyboard.PreviewKeyDownEvent) && guideStep == 1);
        GuideKey(guidePage, Key.Left, Keyboard.PreviewKeyDownEvent);
        ClickGuide("Next");
        GuideShot("guide-2");
        Check("second page offers only Back and Next", TextTree(guidePage).OfType<Button>().Where(b => b.IsVisible)
              .Select(b => b.Name).OrderBy(s => s).SequenceEqual(new[] { "Back", "Next" }));
        FinishGuide();
        Check("cannot finish from the second page", GuideOpen && guideStep == 1 && NeedsGuide(cfg));
        Check("originals disappear in the example only", guideStep == 1 &&
              !GuidePart<FrameworkElement>("Originals").IsVisible && GuidePart<FrameworkElement>("ModeSwitch").IsVisible &&
              !activeDesk && helper == null && writeCount == start);
        LayoutBoard();
        ClickGuide("Back");
        Check("redraw retains page and Back works", guideStep == 0 && GuidePart<FrameworkElement>("Originals").IsVisible);
        ClickGuide("Next");
        ClickGuide("Next");
        GuideShot("guide-3");
        var pointer = GuidePart<Image>("Pointer");
        var highlight = GuidePart<Border>("ExitHighlight");
        var label = GuidePart<TextBlock>("ExitLabel");
        Point tip = pointer.TranslatePoint(new Point(), highlight);
        Point afterText = label.TranslatePoint(new Point(label.ActualWidth, 0), highlight);
        Check("system cursor stays level and clear of menu text", pointer.Source is BitmapSource &&
              new Rect(highlight.RenderSize).Contains(tip) && tip.X > afterText.X + 8 &&
              Math.Abs(tip.Y - highlight.ActualHeight / 2) < 5 &&
              Math.Abs(pointer.RenderTransform.Value.M12) < .0001 && Math.Abs(pointer.RenderTransform.Value.M21) < .0001);
        Check("only final page offers activation, Enter defaults to preview", guideStep == 2 &&
              GuidePart<Button>("Enable").IsVisible && GuidePart<Button>("Done").IsDefault &&
              GuidePart<FrameworkElement>("TrayMenu").IsVisible && !GuidePart<Button>("Next").IsVisible);
        Check("right arrow on the last page cannot choose a mode",
              GuideKey(guidePage, Key.Right, Keyboard.PreviewKeyDownEvent) && GuideOpen && NeedsGuide(cfg));
        ClickGuide("Enable");
        Check("blocked activation stays on guide with feedback", GuideOpen && guideStep == 2 && NeedsGuide(cfg) &&
              GuidePart<TextBlock>("Hint").IsVisible && !activeDesk);
        ClickGuide("Done");
        Check("preview saves once, restores controls and starts no guard", !GuideOpen && !activeDesk &&
              !cfg.autoDesk && search != null && helper == null && writeCount == start + 1);
        LoadConfig();
        Check("no repeat after choosing preview", !NeedsGuide(cfg));

        const string old = "<Config><initialized>true</initialized><compact>false</compact>" +
                           "<opacity>33</opacity><autoDesk>false</autoDesk></Config>";
        File.WriteAllText(file, old);
        LoadConfig();
        Check("old preview users bypass the guide", !NeedsGuide(cfg) && !cfg.compact && cfg.opacity == 33);
        File.Move(file, file + ".old");
        File.WriteAllText(file + ".bak", old);
        LoadConfig();
        Check("a restored legacy backup is still an existing profile", !NeedsGuide(cfg) && cfg.opacity == 33);
        cfg.light = true;
        cfg.autoDesk = true;
        cfg.animate = false;
        Save();
        start = writeCount;
        string before = File.ReadAllText(file);
        Settings();
        root.UpdateLayout();
        var entry = TextTree(body).OfType<TextBlock>().Single(t => t.Text == "使用引导");
        Check("visible settings shortcut opens review by keyboard", entry.IsVisible &&
              GuideKey(entry, Key.Enter, Keyboard.KeyDownEvent) && GuideOpen && guideReview);
        GuideShot("review-light");
        ClickGuide("ReturnToSettings");
        Check("early return is available only on review", !GuideOpen && setup && writeCount == start && cfg.autoDesk);
        BeginGuide(true);
        root.UpdateLayout();
        ClickGuide("Next");
        ClickGuide("Next");
        Check("review never offers to switch modes", !GuidePart<Button>("Enable").IsVisible &&
              !GuidePart<Grid>("Caption").HasAnimatedProperties);
        ChooseGuideDesktop();
        ClickGuide("Done");
        Check("review returns to the same settings with no writes", setup && !GuideOpen && cfg.autoDesk &&
              cfg.opacity == 33 && writeCount == start && File.ReadAllText(file) == before);
        BeginGuide(true);
        Width = 530;
        Height = 368;
        LayoutBoard();
        root.UpdateLayout();
        var r = guideFrame.TransformToAncestor(root).TransformBounds(new Rect(guideFrame.RenderSize));
        Check("guide fits a small work area", r.Width <= root.ActualWidth + 1 && r.Height <= root.ActualHeight + 1 &&
              GuidePart<Button>("Next").IsVisible);
        Check("Esc leaves review without changing anything",
              GuideKey(guidePage, Key.Escape, Keyboard.PreviewKeyDownEvent) && !GuideOpen && setup &&
              writeCount == start && cfg.autoDesk);
        FocusMode(false);
        cfg.autoDesk = false;
        cfg.guidePending = true;
        BeginGuide(false);
        root.UpdateLayout();
        ClickGuide("Next");
        ClickGuide("Next");
        Settings();
        Check("tray settings cannot choose a mode on the final page", GuideOpen && guideStep == 2 &&
              !setup && NeedsGuide(cfg));
        Check("Escape walks back one page at a time without completing onboarding",
              GuideKey(guidePage, Key.Escape, Keyboard.PreviewKeyDownEvent) && guideStep == 1 &&
              GuideKey(guidePage, Key.Escape, Keyboard.PreviewKeyDownEvent) && guideStep == 0 &&
              GuideOpen && NeedsGuide(cfg) && !activeDesk && helper == null && writeCount == start);
    }
}
