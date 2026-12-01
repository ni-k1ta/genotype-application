using System.Windows;
using System.Windows.Threading;

namespace GenotypeApplication.MVVM.Infrastructure
{
    public static class UIDispatcherHelper
    {
        public static void RunOnUI(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;

            // no WPF application (e.g. unit tests) or already on the UI thread
            if (dispatcher == null || dispatcher.CheckAccess())
                action();
            else
                dispatcher.BeginInvoke(action, DispatcherPriority.Render);
        }
    }
}
