using GenotypeApplication.Models.Structure_Harvester;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace GenotypeApplication.Services.MVVM
{
    public class ChartsBuilderService
    {
        private static readonly OxyColor MarkerColor = OxyColors.SteelBlue;
        private static readonly OxyColor ErrorBarColor = OxyColors.Black;
        private static readonly OxyColor OptimalColor = OxyColor.FromRgb(196, 78, 82);

        public (PlotModel MeanLnPK, PlotModel LnPrimeK, PlotModel LnDoublePrimeK, PlotModel DeltaK) BuildCharts(List<EvannoParametersModel> data)
        {
            return (
                BuildMeanLnPKPlot(data),
                BuildLnPrimeKPlot(data),
                BuildLnDoublePrimeKPlot(data),
                BuildDeltaKPlot(data)
            );
        }

        private PlotModel BuildMeanLnPKPlot(List<EvannoParametersModel> data)
        {
            var model = CreateBasePlotModel("K", "Mean LnP(K)");

            // Вертикальные error bars реализуются через ScatterErrorSeries.
            // Каждая точка: X = K, Y = Mean, ErrorY = Stdev.
            var errorSeries = new ScatterErrorSeries
            {
                MarkerType = MarkerType.Circle,
                MarkerSize = 3,
                MarkerFill = MarkerColor,
                ErrorBarColor = ErrorBarColor,
                ErrorBarStrokeThickness = 0.8,
                ErrorBarStopWidth = 2,
                TrackerFormatString = "K: {2:0}\nMean LnP(K): {4:0.####}\nSD: {ErrorY:0.####}"
            };

            foreach (var row in data)
            {
                // errorX = 0 (без горизонтальных error bars), errorY = stdev
                errorSeries.Points.Add(new ScatterErrorPoint(row.K, row.MeanLnPK, 0, row.StdevLnPK));
            }

            model.Series.Add(errorSeries);

            return model;
        }

        private PlotModel BuildLnPrimeKPlot(List<EvannoParametersModel> data)
        {
            var model = CreateBasePlotModel("K", "Ln'(K)");

            var series = new ScatterSeries
            {
                MarkerType = MarkerType.Circle,
                MarkerSize = 3,
                MarkerFill = MarkerColor
            };

            foreach (var row in data)
            {
                if (row.LnPrimeK is not null)
                    series.Points.Add(new ScatterPoint(row.K, row.LnPrimeK.Value));
            }

            model.Series.Add(series);

            return model;
        }

        private PlotModel BuildLnDoublePrimeKPlot(List<EvannoParametersModel> data)
        {
            var model = CreateBasePlotModel("K", "|Ln''(K)|");

            var series = new ScatterSeries
            {
                MarkerType = MarkerType.Circle,
                MarkerSize = 3,
                MarkerFill = MarkerColor
            };

            foreach (var row in data)
            {
                if (row.LnDoublePrimeK is not null)
                    series.Points.Add(new ScatterPoint(row.K, row.LnDoublePrimeK.Value));
            }

            model.Series.Add(series);

            return model;
        }

        private PlotModel BuildDeltaKPlot(List<EvannoParametersModel> data)
        {
            var model = CreateBasePlotModel("K", "Delta K");

            var series = new LineSeries
            {
                MarkerType = MarkerType.Circle,
                MarkerSize = 3,
                MarkerFill = MarkerColor,
                Color = MarkerColor,
                StrokeThickness = 0.8
            };

            foreach (var row in data)
            {
                if (row.DeltaK is not null)
                    series.Points.Add(new DataPoint(row.K, row.DeltaK.Value));
            }

            model.Series.Add(series);

            // the K with the maximum ΔK is the most likely number of clusters (Evanno et al., 2005)
            var optimal = data.Where(r => r.DeltaK is not null).MaxBy(r => r.DeltaK!.Value);
            if (optimal != null)
            {
                // a thin dashed guide line at the optimal K and a ring around its point, in the chart's own style
                model.Annotations.Add(new LineAnnotation
                {
                    Type = LineAnnotationType.Vertical,
                    X = optimal.K,
                    Color = OptimalColor,
                    LineStyle = LineStyle.Dash,
                    StrokeThickness = 0.8,
                    Text = $"K = {optimal.K}",
                    TextColor = OptimalColor,
                    FontSize = 11,
                    TextOrientation = AnnotationTextOrientation.Horizontal,
                    TextHorizontalAlignment = HorizontalAlignment.Left,
                    TextVerticalAlignment = VerticalAlignment.Top,
                    TextPadding = 4,
                    Layer = AnnotationLayer.BelowSeries
                });
                model.Annotations.Add(new PointAnnotation
                {
                    X = optimal.K,
                    Y = optimal.DeltaK!.Value,
                    Shape = MarkerType.Circle,
                    Size = 5,
                    Fill = OxyColors.Transparent,
                    Stroke = OptimalColor,
                    StrokeThickness = 1
                });
            }

            return model;
        }

        /// <summary>The K with the maximum ΔK, or null when ΔK is not available.</summary>
        public static int? GetOptimalK(IEnumerable<EvannoParametersModel> data) =>
            data.Where(r => r.DeltaK is not null).MaxBy(r => r.DeltaK!.Value)?.K;

        private static PlotModel CreateBasePlotModel(string xTitle, string yTitle)
        {
            var model = new PlotModel
            {
                // отступы для подписей осей
                Padding = new OxyThickness(10, 10, 20, 10)
            };

            model.Axes.Add(new LinearAxis
            {
                Position = AxisPosition.Bottom,
                Title = xTitle,
                MajorStep = 1,
                MinorStep = 1,
                MinimumMajorStep = 1,
                StringFormat = "0",
                MinimumPadding = 0.05,
                MaximumPadding = 0.05,

                MajorGridlineStyle = LineStyle.Solid,
                MajorGridlineColor = OxyColor.FromArgb(60, 0, 0, 0),
                MajorGridlineThickness = 0.75,
                MinorGridlineStyle = LineStyle.Dot,
                MinorGridlineColor = OxyColor.FromArgb(30, 0, 0, 0),
                MinorGridlineThickness = 0.5
            });

            model.Axes.Add(new LinearAxis
            {
                Position = AxisPosition.Left,
                Title = yTitle,
                MinimumPadding = 0.05,
                MaximumPadding = 0.05,

                IntervalLength = 30,

                MajorGridlineStyle = LineStyle.Solid,
                MajorGridlineColor = OxyColor.FromArgb(60, 0, 0, 0),
                MajorGridlineThickness = 0.75,
                MinorGridlineStyle = LineStyle.Dot,
                MinorGridlineColor = OxyColor.FromArgb(30, 0, 0, 0),
                MinorGridlineThickness = 0.5
            });

            return model;
        }
    }
}
