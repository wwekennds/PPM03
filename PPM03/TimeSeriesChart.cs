using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace PPM03;

internal sealed record ChartDataPoint(DateTimeOffset Timestamp, double Value);

internal sealed class TimeSeriesChart : FrameworkElement
{
    private readonly IReadOnlyList<ChartDataPoint> _points;
    private readonly Brush _lineBrush;
    private readonly bool _isDaily;

    public TimeSeriesChart(
        IReadOnlyList<ChartDataPoint> points,
        string unit,
        Brush lineBrush,
        bool isDaily)
    {
        _points = points;
        Unit = unit;
        _lineBrush = lineBrush;
        _isDaily = isDaily;
        MinHeight = 210;
    }

    private string Unit { get; }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 100 || height < 100)
        {
            return;
        }

        if (_points.Count == 0)
        {
            DrawText(
                drawingContext,
                "Нет числовых значений для выбранного показателя",
                14,
                Brushes.Gray,
                new Point(Math.Max(0, (width - 300) / 2), height / 2 - 10));
            return;
        }

        const double left = 64;
        const double right = 18;
        const double top = 14;
        const double bottom = 38;
        var plot = new Rect(left, top, Math.Max(1, width - left - right), Math.Max(1, height - top - bottom));

        var minimum = _points.Min(point => point.Value);
        var maximum = _points.Max(point => point.Value);
        if (minimum == maximum)
        {
            var padding = Math.Max(Math.Abs(minimum) * 0.1, 1);
            minimum -= padding;
            maximum += padding;
        }
        else
        {
            var padding = (maximum - minimum) * 0.08;
            minimum -= padding;
            maximum += padding;
        }

        var gridPen = new Pen(new SolidColorBrush(Color.FromRgb(231, 228, 235)), 1);
        var axisPen = new Pen(new SolidColorBrush(Color.FromRgb(176, 169, 182)), 1);
        for (var index = 0; index <= 4; index++)
        {
            var fraction = index / 4d;
            var y = plot.Bottom - fraction * plot.Height;
            drawingContext.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));

            var value = minimum + fraction * (maximum - minimum);
            var label = value.ToString("0.##", CultureInfo.CurrentCulture);
            var formatted = CreateText(label, 11, Brushes.Gray);
            drawingContext.DrawText(formatted, new Point(plot.Left - formatted.Width - 8, y - formatted.Height / 2));
        }

        drawingContext.DrawLine(axisPen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
        drawingContext.DrawLine(axisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));

        var minimumTime = _points.Min(point => point.Timestamp.UtcDateTime.Ticks);
        var maximumTime = _points.Max(point => point.Timestamp.UtcDateTime.Ticks);
        Point ToScreenPoint(ChartDataPoint point)
        {
            var x = maximumTime == minimumTime
                ? plot.Left + plot.Width / 2
                : plot.Left + (point.Timestamp.UtcDateTime.Ticks - minimumTime)
                    / (double)(maximumTime - minimumTime) * plot.Width;
            var y = plot.Bottom - (point.Value - minimum) / (maximum - minimum) * plot.Height;
            return new Point(x, y);
        }

        var linePen = new Pen(_lineBrush, 2.5);
        for (var index = 1; index < _points.Count; index++)
        {
            drawingContext.DrawLine(linePen, ToScreenPoint(_points[index - 1]), ToScreenPoint(_points[index]));
        }

        var pointPen = new Pen(Brushes.White, 1.5);
        foreach (var point in _points)
        {
            drawingContext.DrawEllipse(_lineBrush, pointPen, ToScreenPoint(point), 4, 4);
        }

        var labelIndexes = new SortedSet<int> { 0, _points.Count / 2, _points.Count - 1 };
        foreach (var index in labelIndexes)
        {
            var point = _points[index];
            var position = ToScreenPoint(point);
            var label = point.Timestamp.ToString(
                _isDaily ? "dd.MM.yyyy" : "dd.MM HH:mm",
                CultureInfo.CurrentCulture);
            var formatted = CreateText(label, 11, Brushes.Gray);
            var labelX = Math.Clamp(position.X - formatted.Width / 2, plot.Left, plot.Right - formatted.Width);
            drawingContext.DrawText(formatted, new Point(labelX, plot.Bottom + 8));
        }

        DrawText(drawingContext, Unit, 11, Brushes.Gray, new Point(2, 0));
    }

    private void DrawText(DrawingContext drawingContext, string text, double fontSize, Brush brush, Point point)
    {
        drawingContext.DrawText(CreateText(text, fontSize, brush), point);
    }

    private FormattedText CreateText(string text, double fontSize, Brush brush)
    {
        return new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            fontSize,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
