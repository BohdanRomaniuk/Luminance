using Microsoft.Maui.Layouts;

namespace Luminance.App.Controls;

/// <summary>Puts its children side by side in columns of the same width; all in a row are equally high.</summary>
public sealed class TileLayout : Layout
{
    public int Columns { get; set; } = 3;
    public double Spacing { get; set; } = 10;

    protected override ILayoutManager CreateLayoutManager() => new Manager(this);

    private sealed class Manager(TileLayout layout) : ILayoutManager
    {
        private double ColumnWidth(double width) => Math.Max((width - (layout.Columns - 1) * layout.Spacing) / layout.Columns, 0);

        private IEnumerable<IView[]> Rows => layout.Where(v => v.Visibility != Visibility.Collapsed).Chunk(layout.Columns);

        public Size Measure(double widthConstraint, double heightConstraint)
        {
            double width = double.IsInfinity(widthConstraint) ? 360 : widthConstraint, height = -layout.Spacing;
            foreach (IView[] row in Rows) height += layout.Spacing + row.Max(v => v.Measure(ColumnWidth(width), double.PositiveInfinity).Height);
            return new Size(width, Math.Max(height, 0));
        }

        public Size ArrangeChildren(Rect bounds)
        {
            double width = ColumnWidth(bounds.Width), y = bounds.Y;
            foreach (IView[] row in Rows)
            {
                double height = row.Max(v => v.DesiredSize.Height);
                for (int i = 0; i < row.Length; ++i) row[i].Arrange(new Rect(bounds.X + i * (width + layout.Spacing), y, width, height));
                y += height + layout.Spacing;
            }
            return bounds.Size;
        }
    }
}
