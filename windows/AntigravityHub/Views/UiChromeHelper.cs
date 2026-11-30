using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using AntigravityHub.Models;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using WpfBinding = System.Windows.Data.Binding;
using WpfButton = System.Windows.Controls.Button;
using WpfCursors = System.Windows.Input.Cursors;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace AntigravityHub.Views;

internal enum ButtonTone
{
    Neutral,
    Vibrant,
    Subtle
}

internal static class UiChromeHelper
{
    public static Style? TryFindStyle(string key) =>
        System.Windows.Application.Current?.TryFindResource(key) as Style;

    public static WpfButton CreateShapeButton(
        UIElement content,
        HubPalette pal,
        Brush background,
        CornerRadius cornerRadius,
        Thickness padding,
        Action onClick,
        ButtonTone tone = ButtonTone.Neutral,
        Brush? borderBrush = null,
        double borderThickness = 0,
        double? width = null,
        double? height = null,
        string? tooltip = null,
        bool stretchHorizontal = false)
    {
        var baseBorder = new Border
        {
            Background = background,
            CornerRadius = cornerRadius,
            Padding = padding,
            SnapsToDevicePixels = true,
            Child = content
        };

        if (borderBrush != null && borderThickness > 0)
        {
            baseBorder.BorderBrush = borderBrush;
            baseBorder.BorderThickness = new Thickness(borderThickness);
        }

        if (width.HasValue) baseBorder.Width = width.Value;
        if (height.HasValue) baseBorder.Height = height.Value;

        var hoverOverlay = new Border
        {
            CornerRadius = cornerRadius,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            IsHitTestVisible = false,
            SnapsToDevicePixels = true
        };

        var (hoverBg, hoverStroke, pressedBg) = ResolveHoverBrushes(pal, tone);
        var overlayStyle = new Style(typeof(Border));

        var ancestorBinding = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(WpfButton), 1);

        var hoverTrigger = new DataTrigger
        {
            Binding = new WpfBinding(nameof(WpfButton.IsMouseOver)) { RelativeSource = ancestorBinding },
            Value = true
        };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg));
        hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, hoverStroke));
        overlayStyle.Triggers.Add(hoverTrigger);

        var pressTrigger = new DataTrigger
        {
            Binding = new WpfBinding(nameof(WpfButton.IsPressed)) { RelativeSource = ancestorBinding },
            Value = true
        };
        pressTrigger.Setters.Add(new Setter(Border.BackgroundProperty, pressedBg));
        overlayStyle.Triggers.Add(pressTrigger);

        hoverOverlay.Style = overlayStyle;

        var rootGrid = new Grid { SnapsToDevicePixels = true };
        if (width.HasValue) rootGrid.Width = width.Value;
        if (height.HasValue) rootGrid.Height = height.Value;
        rootGrid.Children.Add(baseBorder);
        rootGrid.Children.Add(hoverOverlay);

        var btn = new WpfButton
        {
            Content = rootGrid,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalContentAlignment = stretchHorizontal ? WpfHorizontalAlignment.Stretch : WpfHorizontalAlignment.Center,
            VerticalContentAlignment = WpfVerticalAlignment.Center,
            Cursor = WpfCursors.Hand,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true
        };

        if (TryFindStyle("FlatButtonStyle") is Style flatStyle)
            btn.Style = flatStyle;
        if (stretchHorizontal)
            btn.HorizontalAlignment = WpfHorizontalAlignment.Stretch;
        if (!string.IsNullOrEmpty(tooltip))
            btn.ToolTip = tooltip;

        btn.Click += (_, _) => onClick();
        return btn;
    }

    public static WpfButton CreateTextButton(
        string text,
        HubPalette pal,
        Brush bg,
        Brush fg,
        CornerRadius cornerRadius,
        Thickness padding,
        Action onClick,
        double fontSize = 10,
        FontWeight? fontWeight = null,
        ButtonTone tone = ButtonTone.Neutral,
        Brush? borderBrush = null,
        double borderThickness = 0,
        string? tooltip = null,
        bool stretchHorizontal = false)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            FontWeight = fontWeight ?? FontWeights.SemiBold,
            Foreground = fg,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = WpfVerticalAlignment.Center
        };

        return CreateShapeButton(
            label,
            pal,
            bg,
            cornerRadius,
            padding,
            onClick,
            tone,
            borderBrush,
            borderThickness,
            tooltip: tooltip,
            stretchHorizontal: stretchHorizontal);
    }

    public static WpfButton CreateIconButton(
        string glyph,
        HubPalette pal,
        Brush bg,
        Brush fg,
        double width,
        double height,
        double radius,
        string tooltip,
        Action onClick,
        double fontSize = 11,
        ButtonTone tone = ButtonTone.Neutral)
    {
        var glyphBlock = new TextBlock
        {
            Text = glyph,
            FontSize = fontSize,
            FontWeight = FontWeights.Bold,
            Foreground = fg,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = WpfVerticalAlignment.Center
        };

        return CreateShapeButton(
            glyphBlock,
            pal,
            bg,
            new CornerRadius(radius),
            new Thickness(0),
            onClick,
            tone,
            width: width,
            height: height,
            tooltip: tooltip);
    }

    public static WpfButton CreateGradientPillButton(
        string text,
        HubPalette pal,
        string startHex,
        string endHex,
        Brush fg,
        string tooltip,
        Action onClick,
        double cornerRadius = 999,
        Thickness? padding = null,
        double fontSize = 9.5)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            FontWeight = FontWeights.Bold,
            Foreground = fg,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = WpfVerticalAlignment.Center
        };

        var grad = new LinearGradientBrush(HubPalette.FromHex(startHex), HubPalette.FromHex(endHex), 0);
        grad.Freeze();

        return CreateShapeButton(
            label,
            pal,
            grad,
            new CornerRadius(cornerRadius),
            padding ?? new Thickness(9, 4, 9, 4),
            onClick,
            ButtonTone.Vibrant,
            tooltip: tooltip);
    }

    public static CheckBox BuildSwitchRow(HubPalette pal, string label, bool isChecked, Action<bool> onToggle)
    {
        var cb = new CheckBox
        {
            IsChecked = isChecked,
            Margin = new Thickness(0, 3, 0, 3),
            VerticalContentAlignment = WpfVerticalAlignment.Center,
            Background = HubPalette.Brush("#6366F1"),
            BorderBrush = pal.IsDark ? HubPalette.Brush("#334155") : HubPalette.Brush("#CBD5E1"),
            Cursor = WpfCursors.Hand,
            Content = new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = pal.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            }
        };

        if (TryFindStyle("ModernSwitchStyle") is Style switchStyle)
            cb.Style = switchStyle;

        cb.Checked += (_, _) => onToggle(true);
        cb.Unchecked += (_, _) => onToggle(false);
        return cb;
    }

    public static ComboBox BuildThemeComboBox<T>(
        HubPalette pal,
        IEnumerable<(T value, string label)> items,
        T selectedValue,
        Action<T> onChanged,
        Action? onDropDownClosed = null)
    {
        var itemList = items.Select(i => new ComboBoxItem
        {
            Tag = i.value,
            Content = i.label
        }).ToList();

        var selectedIdx = itemList.FindIndex(i => EqualityComparer<T>.Default.Equals((T)i.Tag!, selectedValue));
        var cb = new ComboBox
        {
            ItemsSource = itemList,
            SelectedIndex = Math.Max(0, selectedIdx)
        };

        var styleKey = pal.IsDark ? "ModernComboBoxDarkStyle" : "ModernComboBoxLightStyle";
        if (TryFindStyle(styleKey) is Style comboStyle)
            cb.Style = comboStyle;

        cb.SelectionChanged += (_, _) =>
        {
            if (cb.SelectedItem is ComboBoxItem cbi && cbi.Tag is T val)
                onChanged(val);
        };
        if (onDropDownClosed != null)
        {
            cb.DropDownClosed += (_, _) => onDropDownClosed();
        }
        return cb;
    }

    private static (Brush hoverBg, Brush hoverStroke, Brush pressedBg) ResolveHoverBrushes(HubPalette pal, ButtonTone tone)
    {
        return tone switch
        {
            ButtonTone.Vibrant => (
                HubPalette.Brush("#FFFFFF", 0.16),
                HubPalette.Brush("#FFFFFF", 0.35),
                HubPalette.Brush("#000000", 0.12)),
            _ when pal.IsDark => (
                HubPalette.Brush("#FFFFFF", 0.10),
                HubPalette.Brush("#FFFFFF", 0.22),
                HubPalette.Brush("#FFFFFF", 0.16)),
            _ => (
                HubPalette.Brush("#0F172A", 0.07),
                HubPalette.Brush("#0F172A", 0.15),
                HubPalette.Brush("#0F172A", 0.12))
        };
    }
}
