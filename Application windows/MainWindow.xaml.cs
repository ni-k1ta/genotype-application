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