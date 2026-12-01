using GenotypeApplication.Interfaces;
using GenotypeApplication.MVVM.Infrastructure;
using GenotypeApplication.Services.Application_configuration.Logger;
using System.Runtime.ExceptionServices;

namespace GenotypeApplication.Services.Application_configuration.External_program_interaction
{
    /// <summary>
    /// Common part of the services that run an external program: running state, cancellation,
    /// progress reporting and parallel execution of independent units (e.g. one run per K).
    /// </summary>
    public abstract class ExternalProgramServiceBase
    {
        protected readonly IDirectoryService _directoryService;
        protected readonly IFileService _fileService;
        protected readonly ProgramLogger _logger;

        private readonly object _lock = new();
        private bool _isRunning;
        private CancellationTokenSource? _cts;

        public event Action<double>? ProgressChanged;

        protected ExternalProgramServiceBase(IDirectoryService directoryService, IFileService fileService, ProgramLogger logger)
        {
            _directoryService = directoryService;
            _fileService = fileService;
            _logger = logger;
        }

        public bool IsRunning
        {
            get { lock (_lock) return _isRunning; }
            private set { lock (_lock) _isRunning = value; }
        }

        public void StopExecution()
        {
            lock (_lock)
            {
                if (_cts is { IsCancellationRequested: false })
                    _cts.Cancel();
            }
        }

        /// <summary>Executes one run of the program (or a batch of runs) with running state and cancellation handled.</summary>
        protected async Task ExecuteAsync(Func<CancellationToken, Task> execution)
        {
            CancellationTokenSource cts;
            lock (_lock)
            {
                if (_isRunning) throw new InvalidOperationException("The program is already running.");
                _cts = CancellationTokenSource.CreateLinkedTokenSource(AppLifetime.GlobalCts.Token);
                cts = _cts;
                _isRunning = true;
            }

            try
            {
                await execution(cts.Token);
            }
            finally
            {
                lock (_lock)
                {
                    _cts = null;
                    _isRunning = false;
                }
                cts.Dispose();
            }
        }

        /// <summary>
        /// Runs independent units in parallel (at most <paramref name="coresCount"/> at a time).
        /// The first failed unit stops the remaining ones and its exception is rethrown;
        /// cancellation by the user results in <see cref="OperationCanceledException"/>.
        /// Each unit has its own log, assembled into the program log in the order of <paramref name="units"/>.
        /// </summary>
        protected async Task RunUnitsAsync<TUnit>(
            IReadOnlyList<TUnit> units,
            Func<TUnit, string> unitKey,
            int coresCount,
            Func<TUnit, UnitContext, Task> runUnit,
            CancellationToken cancellationToken,
            int alreadyCompletedUnits = 0)
        {
            if (coresCount <= 0) throw new ArgumentException("coresCount must be > 0.");

            _logger.RecoverOrphanedUnits();

            var progress = new double[units.Count];
            // units completed in a previous (interrupted) run count towards the overall progress
            var totalUnits = Math.Max(1, units.Count + alreadyCompletedUnits);
            ExceptionDispatchInfo? failure = null;

            using var failureCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            using var semaphore = new SemaphoreSlim(coresCount, coresCount);

            void ReportProgress(int index, double value)
            {
                double total;
                lock (progress)
                {
                    progress[index] = Math.Clamp(value, 0, 100);
                    total = (progress.Sum() + alreadyCompletedUnits * 100.0) / totalUnits;
                }
                ProgressChanged?.Invoke(total);
            }

            async Task RunOneAsync(int index)
            {
                var unit = units[index];
                var token = failureCts.Token;

                await semaphore.WaitAsync(token);
                try
                {
                    token.ThrowIfCancellationRequested();

                    var context = new UnitContext(_logger.ForUnit(unitKey(unit)), token, value => ReportProgress(index, value));
                    await runUnit(unit, context);

                    ReportProgress(index, 100);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Interlocked.CompareExchange(ref failure, ExceptionDispatchInfo.Capture(ex), null);
                    failureCts.Cancel();
                    throw;
                }
                finally
                {
                    semaphore.Release();
                }
            }

            try
            {
                await Task.WhenAll(Enumerable.Range(0, units.Count).Select(RunOneAsync));
            }
            catch (Exception) when (failure != null)
            {
                failure.Throw();
            }
            finally
            {
                _logger.AssembleUnitLogs(units.Select(unitKey).Distinct().ToList());
            }
        }

        /// <summary>Single (non-parallel) progress report, e.g. for programs without units.</summary>
        protected void ReportProgress(double value) => ProgressChanged?.Invoke(value);
    }

    public sealed class UnitContext
    {
        public UnitContext(ProgramLogger logger, CancellationToken cancellationToken, Action<double> reportProgress)
        {
            Logger = logger;
            CancellationToken = cancellationToken;
            _reportProgress = reportProgress;
        }

        private readonly Action<double> _reportProgress;

        public ProgramLogger Logger { get; }
        public CancellationToken CancellationToken { get; }

        /// <summary>Progress of this unit in percent (0-100).</summary>
        public void ReportProgress(double value) => _reportProgress(value);
    }
}
