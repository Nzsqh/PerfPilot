using System.Windows;
using System.Windows.Media;

namespace PerfPilot.App.Controls;

/// <summary>
/// Graphique de performances léger (aire + courbe), dessiné directement via OnRender :
/// aucune bibliothèque externe et un coût de rendu minimal.
/// </summary>
public sealed class SparklineChart : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(SparklineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(SparklineChart),
        new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(SparklineChart),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(
        nameof(Capacity), typeof(int), typeof(SparklineChart),
        new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen GridPen = CreateGridPen();

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>Valeur maximale de l'axe vertical. 0 = échelle automatique.</summary>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 2 || h <= 2)
        {
            return;
        }

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        for (int i = 1; i < 4; i++)
        {
            var y = Math.Round(h * i / 4) + 0.5;
            dc.DrawLine(GridPen, new Point(0, y), new Point(w, y));
        }

        var values = Values;
        if (values is null || values.Count < 2)
        {
            return;
        }

        var max = Maximum > 0 ? Maximum : Math.Max(1, values.Max() * 1.15);
        var capacity = Math.Max(Capacity, values.Count);
        var step = w / (capacity - 1);
        var offset = (capacity - values.Count) * step;

        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var lc = line.Open())
        using (var ac = area.Open())
        {
            Point Map(int index) => new(offset + (index * step), h - (Math.Clamp(values[index], 0, max) / max * (h - 2)) - 1);

            var first = Map(0);
            lc.BeginFigure(first, false, false);
            ac.BeginFigure(new Point(first.X, h), true, true);
            ac.LineTo(first, false, false);
            for (int i = 1; i < values.Count; i++)
            {
                var p = Map(i);
                lc.LineTo(p, true, true);
                ac.LineTo(p, false, false);
            }

            ac.LineTo(new Point(offset + ((values.Count - 1) * step), h), false, false);
        }

        line.Freeze();
        area.Freeze();

        var color = Stroke is SolidColorBrush s ? s.Color : Colors.DodgerBlue;
        var fill = new LinearGradientBrush(Color.FromArgb(90, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 90);
        fill.Freeze();
        var pen = new Pen(Stroke, 2) { LineJoin = PenLineJoin.Round };
        pen.Freeze();

        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, pen, line);
    }

    private static Pen CreateGridPen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1) { DashStyle = DashStyles.Dot };
        pen.Freeze();
        return pen;
    }
}
