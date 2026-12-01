namespace GenotypeApplication.Models.Distruct
{
    /// <summary>
    /// Cluster colors of a Distruct configuration (stored next to its parameter file).
    /// </summary>
    public class DistructColorSettings
    {
        /// <summary>Colors chosen in the cluster color dialog (named Distruct colors or grayscale values).</summary>
        public List<ClusterColorItem> CustomColors { get; set; } = new();

        /// <summary>Selected ColorBrewer scheme family (e.g. "Set1") and the generated color names.</summary>
        public string? ColorBrewerFamily { get; set; }
        public List<ClusterColorItem> ColorBrewerColors { get; set; } = new();

        /// <summary>File name of a user supplied permutation/colors file (copied into the "Optional" folder).</summary>
        public string? ClustPermFileName { get; set; }

        public DistructColorSettings Clone() => new()
        {
            CustomColors = CustomColors.Select(CloneItem).ToList(),
            ColorBrewerFamily = ColorBrewerFamily,
            ColorBrewerColors = ColorBrewerColors.Select(CloneItem).ToList(),
            ClustPermFileName = ClustPermFileName
        };

        public bool IsSameAs(DistructColorSettings other) =>
            ColorBrewerFamily == other.ColorBrewerFamily &&
            string.Equals(ClustPermFileName ?? string.Empty, other.ClustPermFileName ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
            SameItems(CustomColors, other.CustomColors) &&
            SameItems(ColorBrewerColors, other.ColorBrewerColors);

        private static bool SameItems(List<ClusterColorItem> a, List<ClusterColorItem> b) =>
            a.Count == b.Count && a.Zip(b).All(p =>
                p.First.ClusterIndex == p.Second.ClusterIndex &&
                p.First.ColorName == p.Second.ColorName &&
                Math.Abs(p.First.GrayscaleValue - p.Second.GrayscaleValue) < 1e-9);

        private static ClusterColorItem CloneItem(ClusterColorItem item) => new()
        {
            ClusterIndex = item.ClusterIndex,
            ColorName = item.ColorName,
            GrayscaleValue = item.GrayscaleValue
        };
    }
}
