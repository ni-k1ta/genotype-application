namespace GenotypeApplication.MVVM.Infrastructure
{
    /// <summary>
    /// Application-wide cancellation: cancelled when the project window (or the application) is closed,
    /// so that all running external programs are stopped.
    /// </summary>
    public static class AppLifetime
    {
        public static CancellationTokenSource GlobalCts { get; private set; } = new();

        public static void Reset()
        {
            GlobalCts = new CancellationTokenSource();
        }

        public static void CancelAll()
        {
            try { GlobalCts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }
}
