using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace OpenProStreetLauncher
{
    enum StatusLevel { Ok, Warn, Error, Neutral }

    // Lucide vector icon path constants (24x24 viewBox, stroke-width 1.75).
    static class Icons
    {
        public const string Home = "M3 9l9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M9 22V12h6v10";
        public const string Package = "M16.5 9.4l-9-5.19 M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z M3.27 6.96L12 12.01l8.73-5.05 M12 22.08V12";
        public const string Download = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5 M12 15V3";
        public const string Sliders = "M4 21v-7 M4 10V3 M12 21v-9 M12 8V3 M20 21v-5 M20 12V3 M1 14h6 M9 8h6 M17 16h6";
        public const string Play = "M6 3l14 9-14 9V3z";
        public const string Folder = "M22 19a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5l2 3h9a2 2 0 0 1 2 2z";
        public const string Shield = "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z";
        public const string Cpu = "M4 4h16v16H4z M9 9h6v6H9z M9 1v3 M15 1v3 M9 20v3 M15 20v3 M20 9h3 M20 14h3 M1 9h3 M1 14h3";
        public const string Wrench = "M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z";
        public const string Gamepad = "M6 12h4 M8 10v4 M15 13h.01 M18 11h.01 M17.32 5H6.68a4 4 0 0 0-3.978 3.59c-.006.052-.01.101-.017.152C2.604 9.416 2 14.456 2 16a3 3 0 0 0 3 3c1 0 1.5-.5 2-1l1.414-1.414A2 2 0 0 1 9.828 16h4.344a2 2 0 0 1 1.414.586L17 18c.5.5 1 1 2 1a3 3 0 0 0 3-3c0-1.545-.604-6.584-.685-7.258-.007-.05-.011-.1-.017-.151A4 4 0 0 0 17.32 5z";
        public const string Sparkles = "M12 3l1.9 5.1L19 10l-5.1 1.9L12 17l-1.9-5.1L5 10l5.1-1.9L12 3z M19 15l.9 2.1L22 18l-2.1.9L19 21l-.9-2.1L16 18l2.1-.9L19 15z";
        public const string Image = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5z M8.5 10a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3z M21 15l-5-5L5 21";
        public const string Layers = "M12 2L2 7l10 5 10-5-10-5z M2 17l10 5 10-5 M2 12l10 5 10-5";
        public const string Wifi = "M5 12.55a11 11 0 0 1 14.08 0 M1.42 9a16 16 0 0 1 21.16 0 M8.53 16.11a6 6 0 0 1 6.95 0 M12 20h.01";
        public const string User = "M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2 M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8z";
        public const string Monitor = "M2 4h20v13H2z M8 21h8 M12 17v4";
        public const string Gauge = "M12 14l4-4 M3.34 19a10 10 0 1 1 17.32 0";
        public const string Camera = "M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2z M12 17a4 4 0 1 0 0-8 4 4 0 0 0 0 8z";
        public const string Sun = "M12 17a5 5 0 1 0 0-10 5 5 0 0 0 0 10z M12 1v2 M12 21v2 M4.22 4.22l1.42 1.42 M18.36 18.36l1.42 1.42 M1 12h2 M21 12h2 M4.22 19.78l1.42-1.42 M18.36 5.64l1.42-1.42";
        public const string MessageSquare = "M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z";
        public const string GitBranch = "M6 3v12 M18 9a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M6 21a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M18 9a9 9 0 0 1-9 9";
        public const string LifeBuoy = "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M12 16a4 4 0 1 0 0-8 4 4 0 0 0 0 8z M4.93 4.93l4.24 4.24 M14.83 14.83l4.24 4.24 M14.83 9.17l4.24-4.24 M4.93 19.07l4.24-4.24";
        public const string AlertTriangle = "M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z M12 9v4 M12 17h.01";
        public const string Terminal = "M4 17l6-6-6-6 M12 19h8";
        public const string Palette = "M12 2a10 10 0 0 0-1 19.95 1.8 1.8 0 0 0 1.9-1.8v-1.2a1.8 1.8 0 0 1 1.8-1.8h1.9a5.4 5.4 0 0 0 5.4-5.4C22 6.4 17.5 2 12 2z";
        public const string Info = "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M12 16v-4 M12 8h.01";
        public const string Disc = "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z";
    }

    // Builders for the DiscImageStudio-styled UI controls; all colors bind dynamically so live Dark/Light switching works.
    static class Ui
    {
        public static readonly IBrush Success = DynamicBrush("SuccessBrush");
        public static readonly IBrush Warning = DynamicBrush("WarningBrush");
        public static readonly IBrush Danger = DynamicBrush("DangerBrush");
        public static readonly IBrush Idle = DynamicBrush("TextMutedBrush");
        public static readonly IBrush Line = DynamicBrush("DividerBrush");

        static IBrush DynamicBrush(string resourceKey) =>
            Application.Current?.TryGetResource(resourceKey, null, out object v) == true && v is IBrush b
                ? b
                : Brushes.Gray;

        public static void Bind(AvaloniaObject target, AvaloniaProperty prop, string resourceKey) =>
            target.Bind(prop, new DynamicResourceExtension(resourceKey));

        public static TextBlock Text(string text, string cls = "body")
        {
            TextBlock t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
            foreach (string c in cls.Split(' ', StringSplitOptions.RemoveEmptyEntries)) t.Classes.Add(c);
            return t;
        }

        public static TextBlock Micro(string text) => Text(text.ToUpperInvariant(), "micro");

        public static Button Button(string text, bool primary = false, Action click = null)
        {
            Button b = new Button { Content = text };
            if (primary) b.Classes.Add("primary");
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        public static Button CompactButton(string text, bool primary = false, Action click = null)
        {
            Button b = Button(text, primary, click);
            b.Classes.Add("compact");
            return b;
        }

        public static Button DangerButton(string text, bool compact = false, Action click = null)
        {
            Button b = new Button { Content = text };
            b.Classes.Add("danger");
            if (compact) b.Classes.Add("compact");
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        public static StackPanel Stack(double spacing, params Control[] children)
        {
            StackPanel p = new StackPanel { Spacing = spacing };
            foreach (Control c in children) p.Children.Add(c);
            return p;
        }

        public static Control Icon(string data, double size = 16, string strokeKey = "TextSecondaryBrush")
        {
            Path p = new Path
            {
                Data = Geometry.Parse(data),
                Stretch = Stretch.None,
                StrokeThickness = 1.9,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
            };
            Bind(p, Shape.StrokeProperty, strokeKey);
            Canvas canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(p);
            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = canvas,
            };
        }

        public static Border IconWell(string iconData, double boxSize = 28, double iconSize = 16, string strokeKey = "TextSecondaryBrush", string bgKey = "Surface2Brush")
        {
            Border well = new Border
            {
                Width = boxSize,
                Height = boxSize,
                CornerRadius = new CornerRadius(boxSize >= 48 ? 8 : 7),
                BorderThickness = new Thickness(1),
                Child = Icon(iconData, iconSize, strokeKey),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Bind(well, Border.BackgroundProperty, bgKey);
            Bind(well, Border.BorderBrushProperty, "DividerBrush");
            return well;
        }

        public static Border StatusPill(out TextBlock label, string text, string bgKey, string fgKey)
        {
            label = Text(text, "badge");
            label.TextWrapping = TextWrapping.NoWrap;
            Bind(label, TextBlock.ForegroundProperty, fgKey);
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = label,
            };
            Bind(pill, Border.BackgroundProperty, bgKey);
            return pill;
        }

        public static void SetPill(Border pill, TextBlock label, string text, StatusLevel level)
        {
            label.Text = text;
            string bgKey = level switch
            {
                StatusLevel.Ok => "SuccessSoftBrush",
                StatusLevel.Warn => "WarningSoftBrush",
                StatusLevel.Error => "DangerSoftBrush",
                _ => "Surface3Brush",
            };
            string fgKey = level switch
            {
                StatusLevel.Ok => "SuccessBrush",
                StatusLevel.Warn => "WarningBrush",
                StatusLevel.Error => "DangerBrush",
                _ => "TextSecondaryBrush",
            };
            Bind(pill, Border.BackgroundProperty, bgKey);
            Bind(label, TextBlock.ForegroundProperty, fgKey);
        }

        public static Border SectionCard(string title, string iconData, params Control[] children)
        {
            StackPanel stack = new StackPanel { Spacing = 10 };
            if (!string.IsNullOrEmpty(title))
            {
                StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 4) };
                if (!string.IsNullOrEmpty(iconData)) head.Children.Add(Icon(iconData, 15, "TextSecondaryBrush"));
                TextBlock titleBlock = Text(title, "card-title");
                titleBlock.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(titleBlock);
                stack.Children.Add(head);
            }
            foreach (Control c in children)
            {
                if (c != null) stack.Children.Add(c);
            }
            Border card = new Border { Child = stack };
            card.Classes.Add("card");
            return card;
        }

        public static Border MonitorCard(string title, string iconData, Control headerRight, Control body, Control footer = null)
        {
            Grid headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(iconData)) left.Children.Add(Icon(iconData, 15, "TextSecondaryBrush"));
            TextBlock t = Text(title, "card-title");
            t.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(t);
            headerGrid.Children.Add(left);
            if (headerRight != null)
            {
                headerRight.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(headerRight, 2);
                headerGrid.Children.Add(headerRight);
            }
            Border headerBand = new Border { Child = headerGrid };
            headerBand.Classes.Add("card-header");

            StackPanel outer = new StackPanel { Spacing = 0 };
            outer.Children.Add(headerBand);
            if (body != null) outer.Children.Add(body);
            if (footer != null)
            {
                Border footerBand = new Border
                {
                    Padding = new Thickness(14, 10),
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    CornerRadius = new CornerRadius(0, 0, 11, 11),
                    Child = footer,
                };
                Bind(footerBand, Border.BackgroundProperty, "Surface2Brush");
                Bind(footerBand, Border.BorderBrushProperty, "DividerBrush");
                outer.Children.Add(footerBand);
            }

            Border card = new Border { Child = outer };
            card.Classes.Add("card-banded");
            return card;
        }

        public static Border DangerCard(string title, Control body, Control action = null)
        {
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Control icon = Icon(Icons.AlertTriangle, 22, "WarningBrush");
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 14, 0);
            g.Children.Add(icon);

            StackPanel textCol = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            TextBlock heading = Text(title, "card-title");
            Bind(heading, TextBlock.ForegroundProperty, "WarningBrush");
            textCol.Children.Add(heading);
            if (body != null)
            {
                if (body is TextBlock tb) Bind(tb, TextBlock.ForegroundProperty, "WarningTextBrush");
                textCol.Children.Add(body);
            }
            Grid.SetColumn(textCol, 1);
            g.Children.Add(textCol);

            if (action != null)
            {
                action.VerticalAlignment = VerticalAlignment.Center;
                action.Margin = new Thickness(14, 0, 0, 0);
                Grid.SetColumn(action, 2);
                g.Children.Add(action);
            }

            Border card = new Border { Child = g };
            card.Classes.Add("danger-card");
            return card;
        }

        public static Border SourceChip(string iconData, string label, TextBlock valueBlock, Control rightAction = null)
        {
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Control icon = Icon(iconData, 15, "TextSecondaryBrush");
            icon.Margin = new Thickness(0, 0, 10, 0);
            g.Children.Add(icon);

            Grid info = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            TextBlock prefix = Text(label, "compact-hint");
            prefix.VerticalAlignment = VerticalAlignment.Center;
            prefix.Margin = new Thickness(0, 0, 8, 0);
            valueBlock.Classes.Add("row-text");
            valueBlock.TextTrimming = TextTrimming.CharacterEllipsis;
            valueBlock.VerticalAlignment = VerticalAlignment.Center;
            info.Children.Add(prefix);
            Grid.SetColumn(valueBlock, 1);
            info.Children.Add(valueBlock);
            Grid.SetColumn(info, 1);
            g.Children.Add(info);

            if (rightAction != null)
            {
                rightAction.VerticalAlignment = VerticalAlignment.Center;
                rightAction.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(rightAction, 2);
                g.Children.Add(rightAction);
            }

            Border chip = new Border { Child = g };
            chip.Classes.Add("source-chip");
            return chip;
        }

        public static Border EmptyStateCard(string iconData, string title, string hint, string ctaLabel = null, Action onCta = null)
        {
            StackPanel stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 400 };
            Border well = IconWell(iconData, 64, 28, "TextMutedBrush", "Surface2Brush");
            well.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(well);

            TextBlock heading = Text(title, "row-text");
            heading.HorizontalAlignment = HorizontalAlignment.Center;
            heading.Margin = new Thickness(0, 14, 0, 0);
            stack.Children.Add(heading);

            TextBlock desc = Text(hint, "hint");
            desc.TextAlignment = TextAlignment.Center;
            desc.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(desc);

            if (!string.IsNullOrEmpty(ctaLabel) && onCta != null)
            {
                Button cta = CompactButton(ctaLabel, true, onCta);
                cta.HorizontalAlignment = HorizontalAlignment.Center;
                cta.Margin = new Thickness(0, 14, 0, 0);
                stack.Children.Add(cta);
            }

            Border card = new Border { Child = stack, Padding = new Thickness(24) };
            card.Classes.Add("card");
            return card;
        }

        public static Border HorizontalRule()
        {
            Border b = new Border { Height = 1 };
            Bind(b, Border.BackgroundProperty, "DividerBrush");
            return b;
        }
    }

    // 2- or 3-option segmented control matching design.md (32px track, 6px Primary active pill, arrow-key navigation).
    sealed class SegmentedControl : Border
    {
        readonly List<Button> m_buttons = new List<Button>();
        int m_selectedIndex;

        public event Action<int> SelectionChanged;

        public int SelectedIndex
        {
            get => m_selectedIndex;
            set
            {
                int clamped = Math.Clamp(value, 0, Math.Max(0, m_buttons.Count - 1));
                if (m_selectedIndex == clamped && m_buttons[clamped].Classes.Contains("active")) return;
                m_selectedIndex = clamped;
                for (int i = 0; i < m_buttons.Count; i++) m_buttons[i].Classes.Set("active", i == clamped);
            }
        }

        public SegmentedControl(string[] options, int initialIndex = 0)
        {
            Classes.Add("segmented-track");
            MinHeight = 32;
            Height = 32;
            HorizontalAlignment = HorizontalAlignment.Left;

            UniformGrid row = new UniformGrid { Rows = 1, Columns = options.Length };
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                Button b = new Button
                {
                    Content = options[i],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Stretch,
                };
                b.Classes.Add("segment");
                b.Click += (s, e) => Select(idx, true);
                b.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Left && idx > 0) { Select(idx - 1, true); m_buttons[idx - 1].Focus(); e.Handled = true; }
                    else if (e.Key == Key.Right && idx + 1 < m_buttons.Count) { Select(idx + 1, true); m_buttons[idx + 1].Focus(); e.Handled = true; }
                };
                m_buttons.Add(b);
                row.Children.Add(b);
            }
            Child = row;
            SelectedIndex = initialIndex;
        }

        public void Select(int index, bool notify = false)
        {
            int prev = m_selectedIndex;
            SelectedIndex = index;
            if (notify && m_selectedIndex != prev) SelectionChanged?.Invoke(m_selectedIndex);
        }
    }

    // Card-grid component status widget replacing the old vertical list row.
    sealed class ComponentCard : Border
    {
        readonly TextBlock m_title;
        readonly TextBlock m_detail = Ui.Text("Checking...", "compact");
        readonly Border m_pill;
        readonly TextBlock m_pillText;
        readonly Button m_action = new Button { IsVisible = false };
        Func<Task> m_onClick;

        public ComponentCard(string title, string iconData)
        {
            Classes.Add("card");
            Padding = new Thickness(14);

            m_title = Ui.Text(title, "card-title");
            m_title.VerticalAlignment = VerticalAlignment.Center;
            m_pill = Ui.StatusPill(out m_pillText, "Checking", "Surface3Brush", "TextSecondaryBrush");

            Grid header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Border well = Ui.IconWell(iconData, 28, 16);
            well.Margin = new Thickness(0, 0, 10, 0);
            header.Children.Add(well);
            Grid.SetColumn(m_title, 1);
            header.Children.Add(m_title);
            Grid.SetColumn(m_pill, 2);
            header.Children.Add(m_pill);

            m_detail.MinHeight = 34;

            m_action.Classes.Add("compact");
            m_action.HorizontalAlignment = HorizontalAlignment.Right;
            m_action.Click += async (s, e) => { if (m_onClick != null) await m_onClick(); };

            DockPanel body = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(header, Dock.Top);
            body.Children.Add(header);
            DockPanel.SetDock(m_action, Dock.Bottom);
            m_action.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(m_action);
            m_detail.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(m_detail);
            Child = body;
        }

        public void Set(StatusLevel level, string badgeText, string detail, string actionLabel = null, Func<Task> onClick = null)
        {
            Ui.SetPill(m_pill, m_pillText, badgeText, level);
            m_detail.Text = detail;
            m_onClick = onClick;
            m_action.IsVisible = actionLabel != null;
            if (actionLabel != null)
            {
                m_action.Content = actionLabel;
                bool promote = level == StatusLevel.Error || level == StatusLevel.Warn;
                m_action.Classes.Set("primary", promote);
            }
        }

        public bool ActionEnabled { set => m_action.IsEnabled = value; }
    }

    // Modal confirmation / alert dialog styled after ConfirmModal (Cancel focused first, Escape dismisses).
    static class Dialog
    {
        public static Task Show(Window owner, string title, string text) => Ask(owner, title, text, "OK", null, false);

        public static async Task<bool> Ask(Window owner, string title, string text, string yes, string no, bool destructive = false)
        {
            bool answer = false;
            Window w = new Window
            {
                Title = title,
                Width = 460,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
            };

            string iconData = destructive ? Icons.AlertTriangle : Icons.Info;
            string iconColor = destructive ? "DangerBrush" : "PrimaryBrush";
            StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            head.Children.Add(Ui.Icon(iconData, 22, iconColor));
            TextBlock heading = Ui.Text(title, "card-title");
            heading.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(heading);

            Button noBtn = no != null ? Ui.Button(no, false, () => w.Close()) : null;
            Button yesBtn = destructive ? Ui.DangerButton(yes, false, () => { answer = true; w.Close(); })
                                        : Ui.Button(yes, true, () => { answer = true; w.Close(); });

            Grid buttons = new Grid { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            if (noBtn != null)
            {
                buttons.ColumnDefinitions = new ColumnDefinitions("Auto,10,Auto");
                noBtn.MinWidth = 88;
                yesBtn.MinWidth = 88;
                buttons.Children.Add(noBtn);
                Grid.SetColumn(yesBtn, 2);
                buttons.Children.Add(yesBtn);
            }
            else
            {
                yesBtn.MinWidth = 88;
                buttons.Children.Add(yesBtn);
            }

            Border surface = new Border
            {
                Padding = new Thickness(20),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Child = Ui.Stack(12, head, Ui.Text(text, "body"), buttons),
            };
            Ui.Bind(surface, Border.BackgroundProperty, "Surface1Brush");
            Ui.Bind(surface, Border.BorderBrushProperty, "DividerBrush");
            w.Content = surface;

            w.Opened += (s, e) => (noBtn ?? yesBtn).Focus();
            w.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    answer = false;
                    w.Close();
                    e.Handled = true;
                }
            };

            await w.ShowDialog(owner);
            return answer;
        }
    }
}
