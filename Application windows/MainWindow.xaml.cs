using GenotypeApplication.MVVM.TreeView;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using GenotypeApplication.MVVM.Infrastructure;
using System.Windows.Controls;

namespace GenotypeApplication
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            FitToWorkArea();

            // on narrow screens the tabs need the whole width, the explorer can be opened when needed
            bool showExplorer = SystemParameters.WorkArea.Width >= NARROW_SCREEN_WIDTH;
            explorerToggle.IsChecked = showExplorer;
            SetExplorerCollapsed(!showExplorer);
        }

        private const double NARROW_SCREEN_WIDTH = 1250;
        private const double EXPLORER_MIN_WIDTH = 150;
        private GridLength _explorerWidth = new(260);

        private void ExplorerToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (explorerPanel != null) SetExplorerCollapsed(explorerToggle.IsChecked != true);
        }

        private void SetExplorerCollapsed(bool collapsed)
        {
            if (collapsed)
            {
                if (explorerPanel.Visibility == Visibility.Visible) _explorerWidth = explorerColumn.Width;

                explorerColumn.MinWidth = 0;
                explorerColumn.Width = GridLength.Auto;
            }
            else
            {
                explorerColumn.Width = _explorerWidth;
                explorerColumn.MinWidth = EXPLORER_MIN_WIDTH;
            }

            explorerPanel.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            explorerSplitter.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>On small screens the window opens maximized instead of extending beyond the screen.</summary>
        private void FitToWorkArea()
        {
            var workArea = SystemParameters.WorkArea;

            if (Width > workArea.Width || Height > workArea.Height)
            {
                MinWidth = Math.Min(MinWidth, workArea.Width);
                MinHeight = Math.Min(MinHeight, workArea.Height);
                Width = Math.Min(Width, workArea.Width);
                Height = Math.Min(Height, workArea.Height);
                WindowState = WindowState.Maximized;
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            AppLifetime.CancelAll();
            base.OnClosing(e);
        }

        private void OpenInExplorer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem menuItem &&
                menuItem.DataContext is FileNodeViewModel node)
            {
                var path = node.IsDirectory
                    ? node.FullPath
                    : System.IO.Path.GetDirectoryName(node.FullPath);

                if (Directory.Exists(path))
                {
                    Process.Start("explorer.exe", path);
                }
            }
        }
    }
}