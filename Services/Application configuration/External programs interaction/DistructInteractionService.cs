using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Models;
using GenotypeApplication.Models.Distruct;
using GenotypeApplication.Services.Application_configuration.Logger;
using GenotypeApplication.Services.Set;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.DirectoryServices.ActiveDirectory;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using static GenotypeApplication.Constants.DistructConstants;

namespace GenotypeApplication.Services.Application_configuration.External_program_interaction
{
    public class DistructInteractionService
    {
        private readonly string DISTRUCT_EXECUTABLE_FILE_NAME = DistructConstants.DISTRUCT_EXECUTABLE_FILE_NAME;
        private readonly string DISTRUCT_FOLDER_NAME = DistructConstants.DISTRUCT_FOLDER_NAME;
        private readonly string DISTRUCT_RESULTS_FOLDER_NAME = DistructConstants.DISTRUCT_RESULTS_FOLDER_NAME;
        private readonly string DISTRUCT_OPTIONAL_FOLDER_NAME = DistructConstants.DISTRUCT_OPTIONAL_FOLDER_NAME;
        private readonly string DISTRUCT_CLUST_PERM_FOLDER = DistructConstants.DISTRUCT_CLUST_PERM_FOLDER;

        private readonly string EXTERNAL_PROGRAMS_FOLDER_PATH = PathConstants.EXTERNAL_PROGRAMS_DEFAULT_FOLDER_PATH;

        private readonly string CLUMPP_FOLDER_NAME = CLUMPPConstants.CLUMPP_FOLDER_NAME;
        private readonly string CLUMPP_RESULTS_FOLDER_NAME = CLUMPPConstants.CLUMPP_RESULTS_FOLDER_NAME;

        private readonly IDirectoryService _directoryService;
        private readonly IFileService _fileService;

        private CancellationTokenSource? _cts;
        private readonly object _lock = new();
        private bool _isRunning;

        public event Action<double>? ProgressChanged;
        private readonly Dictionary<int, double> _unitProgress = new();
        private int _totalUnits = 1;

        ProgramLogger _logger;

        public DistructInteractionService(IDirectoryService directoryService, IFileService fileService, ProgramLogger logger)
        {
            _directoryService = directoryService;
            _fileService = fileService;
            _logger = logger;
        }

        public void PrepareDistructDirectory(string fullCurrentSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            var fullCLUMPPFolderPath = Path.Combine(fullCurrentSetFolderPath, DISTRUCT_FOLDER_NAME);
            Directory.CreateDirectory(fullCLUMPPFolderPath);
        }

        public async Task PrepareConfiguration(string fullCurrentSetFolderPath, string clumppConfigurationName, DistructConfigurationModel configurationModel, string clustPermFilePath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(clumppConfigurationName);
            ArgumentNullException.ThrowIfNull(configurationModel);

            var fullDistructFolderPath = Path.Combine(fullCurrentSetFolderPath, DISTRUCT_FOLDER_NAME);

            if (!_directoryService.IsDirectoryExist(fullDistructFolderPath))
                throw new DirectoryNotFoundException($"The directory {fullDistructFolderPath} does not exist.");

            var fullConfigurationCLUMPPFolderPath = Path.Combine(fullDistructFolderPath, clumppConfigurationName);

            Directory.CreateDirectory(fullConfigurationCLUMPPFolderPath);
            var fullConfigurationFolderPath = Path.Combine(fullConfigurationCLUMPPFolderPath, configurationModel.ParametersName);
            Directory.CreateDirectory(fullConfigurationFolderPath);

            if (!string.IsNullOrWhiteSpace(configurationModel.INFILE_LABEL_ATOP) ||
                !string.IsNullOrWhiteSpace(configurationModel.INFILE_LABEL_BELOW) ||
                !string.IsNullOrWhiteSpace(clustPermFilePath))
            {
                var fullOptionalFolderPath = Path.Combine(fullConfigurationFolderPath, DISTRUCT_OPTIONAL_FOLDER_NAME);

                Directory.CreateDirectory(fullOptionalFolderPath);

                if (!string.IsNullOrWhiteSpace(configurationModel.INFILE_LABEL_ATOP))
                {
                    var fileName = Path.GetFileName(configurationModel.INFILE_LABEL_ATOP);
                    var targetPath = Path.Combine(fullOptionalFolderPath, fileName);
                    _fileService.CopyFile(configurationModel.INFILE_LABEL_ATOP, targetPath);
                    configurationModel.INFILE_LABEL_ATOP = Path.Combine(DISTRUCT_OPTIONAL_FOLDER_NAME, fileName);
                }

                if (!string.IsNullOrWhiteSpace(configurationModel.INFILE_LABEL_BELOW))
                {
                    var fileName = Path.GetFileName(configurationModel.INFILE_LABEL_BELOW);
                    var targetPath = Path.Combine(fullOptionalFolderPath, fileName);
                    _fileService.CopyFile(configurationModel.INFILE_LABEL_BELOW, targetPath);
                    configurationModel.INFILE_LABEL_BELOW = Path.Combine(DISTRUCT_OPTIONAL_FOLDER_NAME, fileName);
                }

                if (!string.IsNullOrWhiteSpace(clustPermFilePath))
                {
                    var fileName = Path.GetFileName(clustPermFilePath);
                    var targetPath = Path.Combine(fullOptionalFolderPath, fileName);
                    _fileService.CopyFile(clustPermFilePath, targetPath);
                }
            }

            var fullConfigurationFilePath = Path.Combine(fullConfigurationFolderPath, configurationModel.ParametersName);

            var configurationParametersLines = DefineParameterModelConverter.GetFormatedLines(configurationModel, "#define").ToList();
            await _fileService.WriteAllLinesAsync(fullConfigurationFilePath, configurationParametersLines);
        }

        public async Task<List<DistructConfigurationModel>> LoadConfigurationsListAsync(string fullSetFolderPath, string CLUMPPConfigurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            if (!_directoryService.IsDirectoryExist(fullSetFolderPath)) throw new DirectoryNotFoundException($"Set folder \"{fullSetFolderPath}\" was not found.");

            var fullDistructFolderPath = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(fullDistructFolderPath)) throw new DirectoryNotFoundException($"Distruct folder was not found in the set folder.");

            string fullFolderWithConfigurationsPath = Path.Combine(fullDistructFolderPath, CLUMPPConfigurationName);
            if (!_directoryService.IsDirectoryExist(fullFolderWithConfigurationsPath)) throw new ActiveDirectoryObjectExistsException();

            try
            {
                List<DistructConfigurationModel> configurations = new();

                foreach (var configurationFolder in Directory.EnumerateDirectories(fullFolderWithConfigurationsPath))
                {
                    var configurationName = Path.GetFileName(configurationFolder);

                    var (configuration, _, _) = await LoadConfigurationAsync(fullSetFolderPath, CLUMPPConfigurationName, configurationName);

                    configurations.Add(configuration);
                }

                return configurations;
            }
            catch (Exception) { throw; }
        }
        public async Task<(DistructConfigurationModel configuration, int kFrom, int kTo)> LoadConfigurationAsync(string fullSetFolderPath, string CLUMPPConfigurationName, string configurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            if (!_directoryService.IsDirectoryExist(fullSetFolderPath)) throw new DirectoryNotFoundException($"Set folder \"{fullSetFolderPath}\" was not found.");

            var fullDistructFolderPath = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(fullDistructFolderPath)) throw new DirectoryNotFoundException($"Distruct folder was not found in the set folder.");

            string fullFolderWithConfigurationsPath = Path.Combine(fullDistructFolderPath, CLUMPPConfigurationName);

            string fullConfigurationFolderPath = Path.Combine(fullFolderWithConfigurationsPath, configurationName);

            try
            {
                string fullConfigurationFilePath = Path.Combine(fullConfigurationFolderPath, configurationName);

                DistructConfigurationModel configurationModel = new();

                var parameterLines = await _fileService.ReadAllLinesAsync(fullConfigurationFilePath);
                DefineParameterModelConverter.PopulateModelFromLines(configurationModel, parameterLines, "#define");

                int kMin = int.MaxValue, kMax = 0;
                bool found = false;

                var resultsPath = Path.Combine(fullConfigurationFolderPath, DISTRUCT_RESULTS_FOLDER_NAME);
                if (_directoryService.IsDirectoryExist(resultsPath) && !_directoryService.IsDirectoryEmpty(resultsPath))
                {
                    var regex = new Regex(@"^K(\d+)\.ps$", RegexOptions.Compiled);

                    foreach (var filePath in Directory.EnumerateFiles(resultsPath))
                    {
                        var match = regex.Match(Path.GetFileName(filePath));
                        if (!match.Success)
                            continue;

                        found = true;
                        int k = int.Parse(match.Groups[1].Value);

                        if (k < kMin) kMin = k;
                        if (k > kMax) kMax = k;
                    }

                    if (!found)
                    {
                        kMax = 0;
                        kMin = 0;
                    }
                }

                configurationModel.ParametersName = configurationName;

                return (configurationModel, kMin, kMax);
            }
            catch (Exception) { throw; }
        }
        private record DistructJob(int K, string ParametersFileName, string InputFilePopqPath, string InputFileIndvqPath, string OutFilePath);
        private List<DistructJob> BuildJobs(int kFrom, int kTo, string configurationName, string clumppConfigurationName)
        {
            var jobs = new List<DistructJob>();

            for (int k = kFrom; k <= kTo; k++)
            {
                jobs.Add(new DistructJob(
                    k,
                    configurationName,
                    Path.Combine("..", "..", "..", CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.popq"),
                    Path.Combine("..", "..", "..", CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.indq"),
                    Path.Combine(DISTRUCT_RESULTS_FOLDER_NAME, $"K{k}.ps")
                    ));
            }

            return jobs;
        }

        public async Task StartExecution(string configurationName, int kFrom, int kTo, string fullSetFolderPath, string clumppConfigurationName, string clustPermFilePath, ObservableCollection<ClusterColorItem> clusterColors, bool isGrayscale, int coresCount)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(clumppConfigurationName);

            if (kFrom > kTo)
                throw new ArgumentException($"kFrom ({kFrom}) must be <= kTo ({kTo}).");
            if (coresCount <= 0)
                throw new ArgumentException("coresCount must be > 0.");

            var fullCLUMPPResultsFolderPath = Path.Combine(fullSetFolderPath, CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME);
            bool hasCLUMPPResults = _directoryService.IsDirectoryExist(fullCLUMPPResultsFolderPath) && !_directoryService.IsDirectoryEmpty(fullCLUMPPResultsFolderPath);
            if (!hasCLUMPPResults)
                throw new FileNotFoundException("CLUMPP results were not found.");

            var fullConfigurationCLUMPPFolderPath = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName);
            if (!_directoryService.IsDirectoryExist(fullConfigurationCLUMPPFolderPath))
                throw new DirectoryNotFoundException(
                    $"The directory {fullConfigurationCLUMPPFolderPath} does not exist.");

            var fullConfigurationFolderPath = Path.Combine(fullConfigurationCLUMPPFolderPath, configurationName);
            if (!_directoryService.IsDirectoryExist(fullConfigurationFolderPath))
                throw new DirectoryNotFoundException(
                    $"The directory {fullConfigurationFolderPath} does not exist.");

            var fullResultsFolderPath = Path.Combine(fullConfigurationFolderPath, DISTRUCT_RESULTS_FOLDER_NAME);
            Directory.CreateDirectory(fullResultsFolderPath);

            var fullDistructExecutableFilePath = Path.Combine(EXTERNAL_PROGRAMS_FOLDER_PATH, DISTRUCT_EXECUTABLE_FILE_NAME);
            if (!File.Exists(fullDistructExecutableFilePath)) throw new FileNotFoundException();

            _logger.RecoverOrphanedUnits();

            var jobs = BuildJobs(
                      kFrom, kTo,
                      configurationName,
                      clumppConfigurationName);

            int completedUnits = 0;

            _totalUnits = jobs.Count;

            lock (_unitProgress)
            {
                _unitProgress.Clear();
            }

            _cts = CancellationTokenSource.CreateLinkedTokenSource(App.GlobalCts.Token);
            var token = _cts.Token;
            IsRunning = true;

            using var semaphore = new SemaphoreSlim(coresCount, coresCount);

            try
            {
                var tasks = jobs.Select(job => RunSingleProcessAsync(
                job,
                _logger.ForUnit($"K={job.K}"),
                fullDistructExecutableFilePath,
                fullConfigurationFolderPath,
                clustPermFilePath,
                clusterColors,
                isGrayscale,
                semaphore,
                token,
                () =>
                {
                    int completed = Interlocked.Increment(ref completedUnits);
                    return (completed, _totalUnits);
                }));

                await Task.WhenAll(tasks);

                var validK = Enumerable.Range(kFrom, kTo - kFrom + 1).ToHashSet();
                var pattern = new Regex(@"^K(\d+)\.", RegexOptions.Compiled);

                var filesToDelete = Directory.GetFiles(fullResultsFolderPath)
                    .Where(f =>
                    {
                        var match = pattern.Match(Path.GetFileName(f));
                        return match.Success && !validK.Contains(int.Parse(match.Groups[1].Value));
                    });

                foreach (var file in filesToDelete)
                {
                    if (File.Exists(file)) File.Delete(file);
                }
            }
            catch (Exception)
            {
                throw;
            }
            finally
            {
                var orderedKeys = new List<string>();
                for (int k = kFrom; k <= kTo; k++)
                        orderedKeys.Add($"K={k}");

                _logger.AssembleUnitLogs(orderedKeys);

                IsRunning = false;
                _cts.Dispose();
                _cts = null;
            }
        }
        private async Task RunSingleProcessAsync(DistructJob job, ProgramLogger unitLogger, string executablePath, string workingDirectory, string clustPermFilePath, ObservableCollection<ClusterColorItem> clusterColors, bool isGrayscale, SemaphoreSlim semaphore, CancellationToken ct, Func<(int completed, int total)> reportProgress)
        {
            await semaphore.WaitAsync(ct);

            Process? process = null;

            try
            {
                ct.ThrowIfCancellationRequested();

                if (!string.IsNullOrWhiteSpace(clustPermFilePath))
                {
                    clustPermFilePath = Path.Combine(DISTRUCT_OPTIONAL_FOLDER_NAME, Path.GetFileName(clustPermFilePath));
                }
                else
                {
                    if (clusterColors != null && clusterColors.Count > 0)
                    {
                        var clustersColorsFolderPath = Path.Combine(workingDirectory, DISTRUCT_CLUST_PERM_FOLDER);
                        Directory.CreateDirectory(clustersColorsFolderPath);

                        clustPermFilePath = CreateClustPermFile(clusterColors, job.K, isGrayscale, clustersColorsFolderPath);
                        clustPermFilePath = Path.Combine(DISTRUCT_CLUST_PERM_FOLDER, Path.GetFileName(clustPermFilePath));
                    }
                }

                var arguments =
                    $"-d {job.ParametersFileName}" +
                    $" -K {job.K}" +
                    $" -p {job.InputFilePopqPath}" +
                    $" -i {job.InputFileIndvqPath}" +
                    $" -o {job.OutFilePath}" +
                    $" -c \"{clustPermFilePath}\"";

                var startInfo = new ProcessStartInfo
                {
                    FileName = executablePath,
                    Arguments = arguments,
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };

                process.OutputDataReceived += (_, e) =>
                {
                    if (string.IsNullOrWhiteSpace(e.Data)) return;

                    if (e.Data.StartsWith("Warning", StringComparison.OrdinalIgnoreCase))
                    {
                        if (e.Data.Contains("could not open file  of permutations and colors. Not to", StringComparison.OrdinalIgnoreCase))
                            unitLogger.Info($"[K={job.K}] {e.Data}");
                        else unitLogger.Warning($"[K={job.K}] {e.Data}");
                    }
                    else
                    {
                        unitLogger.Info($"[K={job.K}] {e.Data}");
                    }
                };

                process.ErrorDataReceived += (_, e) =>
                {
                    if (string.IsNullOrWhiteSpace(e.Data)) return;

                    unitLogger.Error($"[K={job.K}] {e.Data}");
                };

                var fullOutFilePath = Path.Combine(workingDirectory, job.OutFilePath);
                if (File.Exists(fullOutFilePath)) File.Delete(fullOutFilePath);

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                await process.WaitForExitAsync(ct);

                // Distruct returns a non-zero exit code even on success and leaves an empty .ps file on failure,
                // so the result is judged by the output file only
                if (!File.Exists(fullOutFilePath) || new FileInfo(fullOutFilePath).Length == 0)
                {
                    unitLogger.Error($"[K={job.K}] Distruct did not produce the output file.");
                    _cts?.Cancel();
                    throw new InvalidOperationException($"Distruct did not produce results for K={job.K}.");
                }

                //Debug.WriteLine($"Finished [K={job.K}] ExitCode={process.ExitCode}");

                var (completed, total) = reportProgress();

                lock (_unitProgress)
                {
                    _unitProgress[job.K] = 100.0;
                    ReportTotalProgress();
                }
            }
            catch (OperationCanceledException) when (process is { HasExited: false })
            {

                try { process.Kill(entireProcessTree: true); }
                catch (Exception ex)
                {
                    unitLogger.Error($"Failed to kill process: K={job.K}: {ex.Message}");
                }

                throw;
            }
            catch (Exception) { throw; }
            finally
            {
                process?.Dispose();
                semaphore.Release();
            }
        }

        private string CreateClustPermFile(ObservableCollection<ClusterColorItem> clusterColors, int k, bool isGrayscale, string outputFolderPath)
        {
            if (clusterColors == null || clusterColors.Count == 0)
                return string.Empty;

            var sb = new StringBuilder();
            foreach (var item in clusterColors.Where(i => i.ClusterIndex <= k))
            {
                if (isGrayscale)
                    sb.AppendLine($"{item.ClusterIndex} {item.GrayscaleValue.ToString("F3", CultureInfo.InvariantCulture)}");
                else
                    sb.AppendLine($"{item.ClusterIndex} {item.ColorName}");
            }

            var clustPermFilePath = Path.Combine(outputFolderPath, $"clust_k{k}.perm");
            File.WriteAllText(clustPermFilePath, sb.ToString());
            return clustPermFilePath;
        }

        public async Task GeneratePreviewsForRangeAsync(
        string fullSetFolderPath,
        string clumppConfigurationName,
        string configurationName,
        int kFrom,
        int kTo,
        string clustPermFilePath,
        ObservableCollection<ClusterColorItem> clusterColors,
        bool isGrayscale,
        IProgress<PreviewItem> progress,
        CancellationToken cancellationToken)
        {
            if (kFrom > kTo)
                throw new ArgumentException($"kFrom ({kFrom}) must be <= kTo ({kTo}).");

            if (!string.IsNullOrWhiteSpace(clustPermFilePath) && !File.Exists(clustPermFilePath))
                throw new FileNotFoundException("ClustPerm file was not found.", clustPermFilePath);

            var fullCLUMPPResultsFolderPath = Path.Combine(
                fullSetFolderPath, CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME);
            bool hasCLUMPPResults = _directoryService.IsDirectoryExist(fullCLUMPPResultsFolderPath)
                                    && !_directoryService.IsDirectoryEmpty(fullCLUMPPResultsFolderPath);
            if (!hasCLUMPPResults)
                throw new FileNotFoundException("CLUMPP results were not found.");

            var fullConfigurationCLUMPPFolderPath = Path.Combine(
                fullSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName);
            var fullConfigurationFolderPath = Path.Combine(fullConfigurationCLUMPPFolderPath, configurationName);
            var fullResultsFolderPath = Path.Combine(fullConfigurationFolderPath, "tmp");
            Directory.CreateDirectory(fullResultsFolderPath);

            var fullDistructExecutableFilePath = Path.Combine(EXTERNAL_PROGRAMS_FOLDER_PATH, DISTRUCT_EXECUTABLE_FILE_NAME);
            if (!File.Exists(fullDistructExecutableFilePath))
                throw new FileNotFoundException("Distruct executable file not found.", fullDistructExecutableFilePath);

            string ghostscriptPath = Path.Combine(EXTERNAL_PROGRAMS_FOLDER_PATH, "gswin64c.exe");
            if (!File.Exists(ghostscriptPath))
                throw new FileNotFoundException("Ghostscript executable file not found.", ghostscriptPath);

            try
            {
                for (int k = kFrom; k <= kTo; k++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var item = await RunSinglePreviewAsync(
                        k,
                        configurationName,
                        clumppConfigurationName,
                        clustPermFilePath,
                        clusterColors,
                        isGrayscale,
                        fullConfigurationFolderPath,
                        fullResultsFolderPath,
                        fullDistructExecutableFilePath,
                        ghostscriptPath,
                        cancellationToken);

                    progress?.Report(item);
                }
            }
            finally
            {
                _directoryService.DeleteDirectory(fullResultsFolderPath);
            }
        }

        private async Task<PreviewItem> RunSinglePreviewAsync(
        int k,
        string configurationName,
        string clumppConfigurationName,
        string clustPermFilePath,
        ObservableCollection<ClusterColorItem> clusterColors,
        bool isGrayscale,
        string fullConfigurationFolderPath,
        string fullResultsFolderPath,
        string fullDistructExecutableFilePath,
        string ghostscriptPath,
        CancellationToken cancellationToken)
        {
            var job = new DistructJob(
                k,
                configurationName,
                Path.Combine("..", "..", "..", CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.popq"),
                Path.Combine("..", "..", "..", CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.indq"),
                Path.Combine("tmp", $"K{k}.ps")
            );

            Process? process = null;

            try
            {
                var effectiveClustPermPath = clustPermFilePath;
                if (string.IsNullOrEmpty(effectiveClustPermPath))
                {
                    var createdPath = CreateClustPermFile(clusterColors, job.K, isGrayscale, fullResultsFolderPath);
                    effectiveClustPermPath = Path.Combine("tmp", Path.GetFileName(createdPath));
                }

                var arguments =
                    $"-d {job.ParametersFileName}" +
                    $" -K {job.K}" +
                    $" -p {job.InputFilePopqPath}" +
                    $" -i {job.InputFileIndvqPath}" +
                    $" -o {job.OutFilePath}" +
                    (string.IsNullOrWhiteSpace(effectiveClustPermPath)
                        ? string.Empty
                        : $" -c \"{effectiveClustPermPath}\"");

                var startInfo = new ProcessStartInfo
                {
                    FileName = fullDistructExecutableFilePath,
                    Arguments = arguments,
                    WorkingDirectory = fullConfigurationFolderPath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
                process.Start();
                // read both streams asynchronously so the UI thread is not blocked and the pipes cannot deadlock
                var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken);
                string stdout = await stdoutTask;
                string stderr = await stderrTask;

                Debug.WriteLine($"Exit code: {process.ExitCode}");
                Debug.WriteLine($"STDOUT: {stdout}");
                Debug.WriteLine($"STDERR: {stderr}");

                string inputFilePath = Path.Combine(fullResultsFolderPath, $"K{job.K}.ps");
                if (!File.Exists(inputFilePath))
                    throw new FileNotFoundException("Input file not found.", inputFilePath);

                string outputFileBaseName = Path.GetFileNameWithoutExtension(inputFilePath);

                var bbox = await GetBoundingBoxAsync(ghostscriptPath, inputFilePath);

                var settings = FormatMap.Get(DistructConstants.OutputFormat.Png);
                var fileName = $"{outputFileBaseName}{settings.Extension}";
                var outputFilePath = Path.Combine(fullResultsFolderPath, fileName);

                var args = new List<string>
                {
                    "-dNOPAUSE",
                    "-dBATCH",
                    "-dSAFER",
                    $"-sDEVICE={settings.Device}",
                    $"-sOutputFile=\"{outputFilePath}\"",
                    $"-dDEVICEWIDTHPOINTS={bbox.Width}",
                    $"-dDEVICEHEIGHTPOINTS={bbox.Height}",
                    "-dFIXEDMEDIA",
                    "-r300",
                    $"\"{inputFilePath}\""
                };

                var ghostlibArgs = string.Join(" ", args);
                await RunGhostscriptAsync(ghostscriptPath, ghostlibArgs);

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.UriSource = new Uri(outputFilePath);
                bitmap.EndInit();
                bitmap.Freeze();

                return new PreviewItem { K = k, Image = bitmap };
            }
            catch (OperationCanceledException) when (process is { HasExited: false })
            {
                try { process.Kill(entireProcessTree: true); }
                catch { /* ignore kill errors */ }
                throw;
            }
            finally
            {
                process?.Dispose();
            }
        }
        //public async Task<BitmapImage> GeneratePreviewForKAsync(string fullSetFolderPath, string clumppConfigurationName, string configurationName, int k, string clustPermFilePath, ObservableCollection<ClusterColorItem> clusterColors, bool isGrayscale)
        //{
        //    if (!string.IsNullOrWhiteSpace(clustPermFilePath) && !File.Exists(clustPermFilePath))
        //        throw new FileNotFoundException("ClustPerm file was not found.", clustPermFilePath);

        //    var fullCLUMPPResultsFolderPath = Path.Combine(fullSetFolderPath, CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME);
        //    bool hasCLUMPPResults = _directoryService.IsDirectoryExist(fullCLUMPPResultsFolderPath) && !_directoryService.IsDirectoryEmpty(fullCLUMPPResultsFolderPath);
        //    if (!hasCLUMPPResults)
        //        throw new FileNotFoundException("CLUMPP results were not found.");

        //    var fullConfigurationCLUMPPFolderPath = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName);
        //    var fullConfigurationFolderPath = Path.Combine(fullConfigurationCLUMPPFolderPath, configurationName);
        //    var fullResultsFolderPath = Path.Combine(fullConfigurationFolderPath, "tmp");
        //    Directory.CreateDirectory(fullResultsFolderPath);

        //    var fullDistructExecutableFilePath = Path.Combine(EXTERNAL_PROGRAMS_FOLDER_PATH, DISTRUCT_EXECUTABLE_FILE_NAME);

        //    var job = new DistructJob(
        //            k,
        //            configurationName,
        //            Path.Combine("..", "..", "..", CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.popq"),
        //            Path.Combine("..", "..", "..", CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.indq"),
        //            Path.Combine("tmp", $"K{k}.ps")
        //            );

        //    Process? process = null;

        //    try
        //    {
        //        if (string.IsNullOrEmpty(clustPermFilePath))
        //        {
        //            clustPermFilePath = CreateClustPermFile(clusterColors, job.K, isGrayscale, fullResultsFolderPath);
        //            clustPermFilePath = Path.Combine("tmp", Path.GetFileName(clustPermFilePath));
        //        }

        //        var arguments =
        //            $"-d {job.ParametersFileName}" +
        //            $" -K {job.K}" +
        //            $" -p {job.InputFilePopqPath}" +
        //            $" -i {job.InputFileIndvqPath}" +
        //            $" -o {job.OutFilePath}" +

        //            (string.IsNullOrWhiteSpace(clustPermFilePath) ?
        //                string.Empty :
        //                $" -c \"{clustPermFilePath}\"");

        //        var startInfo = new ProcessStartInfo
        //        {
        //            FileName = fullDistructExecutableFilePath,
        //            Arguments = arguments,
        //            WorkingDirectory = fullConfigurationFolderPath,
        //            UseShellExecute = false,
        //            CreateNoWindow = true,
        //            RedirectStandardOutput = false,
        //            RedirectStandardError = false
        //        };

        //        process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };

        //        process.Start();
        //        await process.WaitForExitAsync(App.GlobalCts.Token);


        //        string ghostscriptPath = Path.Combine(EXTERNAL_PROGRAMS_FOLDER_PATH, "gswin64c.exe");
        //        if (!File.Exists(ghostscriptPath)) { throw new FileNotFoundException("Ghostscript executable file not found.", ghostscriptPath); }

        //        string inputFilePath = Path.Combine(fullResultsFolderPath, $"K{job.K}.ps");
        //        if (!File.Exists(inputFilePath)) throw new FileNotFoundException("Input file not found.", inputFilePath);

        //        string outputFileBaseName = Path.GetFileNameWithoutExtension(inputFilePath);

        //        var bbox = await GetBoundingBoxAsync(ghostscriptPath, inputFilePath);

        //        var settings = FormatMap.Get(DistructConstants.OutputFormat.Png);
        //        var fileName = $"{outputFileBaseName}{settings.Extension}";
        //        var outputFilePath = Path.Combine(fullResultsFolderPath, fileName);

        //        var args = new List<string>
        //        {
        //            "-dNOPAUSE",
        //            "-dBATCH",
        //            "-dSAFER",
        //            $"-sDEVICE={settings.Device}",
        //            $"-sOutputFile=\"{outputFilePath}\"",
        //            $"-dDEVICEWIDTHPOINTS={bbox.Width}",
        //            $"-dDEVICEHEIGHTPOINTS={bbox.Height}",
        //            "-dFIXEDMEDIA"
        //        };

        //        args.Add($"-r{300}");
        //        args.Add($"\"{inputFilePath}\"");
        //        var ghostlibArgs = string.Join(" ", args);

        //        try
        //        {
        //            await RunGhostscriptAsync(ghostscriptPath, ghostlibArgs);
        //        }
        //        catch (Exception) { throw; }

        //        var bitmap = new BitmapImage();
        //        bitmap.BeginInit();
        //        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        //        bitmap.UriSource = new Uri(outputFilePath);
        //        bitmap.EndInit();
        //        bitmap.Freeze(); 
        //        return bitmap;
        //    }
        //    catch (OperationCanceledException) when (process is { HasExited: false })
        //    {

        //        try { process.Kill(entireProcessTree: true); }
        //        catch (Exception) { throw; }

        //        throw;
        //    }
        //    catch (Exception) { throw; }
        //    finally
        //    {
        //        process?.Dispose();
        //        _directoryService.DeleteDirectory(fullResultsFolderPath);
        //    }
        //}

        public async Task RenameConfiguration(string fullCurrentSetFolderPath, string clumppConfigurationName, string oldConfigurationName, string newConfigurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(clumppConfigurationName);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(oldConfigurationName);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(newConfigurationName);

            var fullOldConfigurationPath = Path.Combine(fullCurrentSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName, oldConfigurationName);
            var fullNewConfigurationPath = Path.Combine(fullCurrentSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName, newConfigurationName);

            if (string.Equals(oldConfigurationName, newConfigurationName, StringComparison.OrdinalIgnoreCase)) { return; }

            if (!Directory.Exists(fullOldConfigurationPath))
            {
                throw new DirectoryNotFoundException($"Configuration was not found: {fullOldConfigurationPath}");
            }

            if (Directory.Exists(fullNewConfigurationPath))
            {
                throw new IOException($"Configuration with the name {newConfigurationName} already exist.");
            }

            try
            {
                Directory.Move(fullOldConfigurationPath, fullNewConfigurationPath);

                var fullOldConfigurationFilePath = Path.Combine(fullNewConfigurationPath, oldConfigurationName);
                var newConfigurationFilePath = Path.Combine(fullNewConfigurationPath, newConfigurationName);

                if (File.Exists(fullOldConfigurationFilePath))
                {
                    var configurationModel = new DistructConfigurationModel();

                    var parametersLines = await _fileService.ReadAllLinesAsync(fullOldConfigurationFilePath);
                    DefineParameterModelConverter.PopulateModelFromLines(configurationModel, parametersLines, "#define");

                    configurationModel.ParametersName = newConfigurationName;

                    var newParametersLines = DefineParameterModelConverter.GetFormatedLines(configurationModel, "#define").ToList();
                    await _fileService.WriteAllLinesAsync(newConfigurationFilePath, newParametersLines);

                    _fileService.DeleteFile(fullOldConfigurationFilePath);
                }
            }
            catch (Exception) { throw; }
        }

        public bool IsConfigurationExist(string fullCurrentSetFolderPath, string clumppConfigurationName, string configurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            var fullDistructFolderPath = Path.Combine(fullCurrentSetFolderPath, DISTRUCT_FOLDER_NAME);
            var fullCLUMPPConfigurationFolderPath = Path.Combine(fullDistructFolderPath, clumppConfigurationName);
            var fullConfigurationFolderPath = Path.Combine(fullCLUMPPConfigurationFolderPath, configurationName);
            return _directoryService.IsDirectoryExist(fullConfigurationFolderPath);
        }

        public void StopExecution()
        {
            if (_cts is { IsCancellationRequested: false })
                _cts.Cancel();
        }
        private void ReportTotalProgress()
        {
            if (_unitProgress.Count == 0 || _totalUnits == 0) return;
            double total = _unitProgress.Values.Sum() / _totalUnits;
            ProgressChanged?.Invoke(total);
        }
        public bool IsRunning
        {
            get { lock (_lock) return _isRunning; }
            private set { lock (_lock) _isRunning = value; }
        }

        public async Task ExportResultsAsync(string fullSetFolderPath, string clumppConfigurationName, string configurationName, DistructConstants.OutputFormat formats, int k, int orientation)
        {
            string ghostscriptPath = Path.Combine(EXTERNAL_PROGRAMS_FOLDER_PATH, "gswin64c.exe");
            if (!File.Exists(ghostscriptPath)) { throw new FileNotFoundException("Ghostscript executable file not found.", ghostscriptPath); }

            string fullResultsFolderPath = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName, configurationName, DISTRUCT_RESULTS_FOLDER_NAME);
            string inputFilePath = Path.Combine(fullResultsFolderPath, $"K{k}.ps");
            if (!File.Exists(inputFilePath)) { throw new FileNotFoundException("Input file not found.", inputFilePath); }

            string outputFolderPath = Path.Combine(fullResultsFolderPath, "Exported");
            Directory.CreateDirectory(outputFolderPath);

            var bbox = await GetBoundingBoxAsync(ghostscriptPath, inputFilePath);

            string outputFileBaseName = Path.GetFileNameWithoutExtension(inputFilePath);

            foreach (DistructConstants.OutputFormat format in Enum.GetValues(typeof(DistructConstants.OutputFormat)))
            {
                if (format == OutputFormat.None)
                    continue;

                if (!formats.HasFlag(format))
                    continue;

                var settings = FormatMap.Get(format);
                var fileName = $"{outputFileBaseName}{settings.Extension}";
                var outputFilePath = Path.Combine(outputFolderPath, fileName);

                var args = new List<string>
                {
                    "-dNOPAUSE",
                    "-dBATCH",
                    "-dSAFER",
                    $"-sDEVICE={settings.Device}",
                    $"-sOutputFile=\"{outputFilePath}\"",
                    $"-dDEVICEWIDTHPOINTS={bbox.Width}",
                    $"-dDEVICEHEIGHTPOINTS={bbox.Height}",
                    "-dFIXEDMEDIA"
                };

                if (settings.Device == "pdfwrite") { args.Add("-dAutoRotatePages=/None"); }

                if (settings.NeedsResolution) { args.Add($"-r{300}"); }
                args.Add($"\"{inputFilePath}\"");
                var arguments = string.Join(" ", args);

                try
                {
                    await RunGhostscriptAsync(ghostscriptPath, arguments);
                }
                catch (Exception) { throw; }
            }
        }
        private async Task<(int Width, int Height)> GetBoundingBoxAsync(string ghostscriptPath, string inputFilePath)
        {
            var errorOutput = new StringBuilder();

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ghostscriptPath,
                    Arguments = $"-dNOPAUSE -dBATCH -dSAFER -sDEVICE=bbox \"{inputFilePath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                },
                EnableRaisingEvents = true
            };

            process.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null)
                    lock (errorOutput) errorOutput.AppendLine(e.Data);
            };

            process.Start();
            process.BeginErrorReadLine();
            // WaitForExitAsync also waits until the redirected stream is fully read (Exited may fire earlier)
            await process.WaitForExitAsync();
            var bboxExitCode = process.ExitCode;
            process.Dispose();

            ThrowIfGhostscriptCouldNotStart(bboxExitCode);

            var output = errorOutput.ToString();
            var match = Regex.Match(output, @"%%HiResBoundingBox:\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)");

            if (!match.Success)
            {
                match = Regex.Match(output, @"%%BoundingBox:\s+(-?\d+)\s+(-?\d+)\s+(-?\d+)\s+(-?\d+)");
            }

            if (!match.Success)
                throw new Exception($"Failed to read the PostScript file: {Path.GetFileName(inputFilePath)}. The file may be empty or corrupted.");

            double x2 = double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            double y2 = double.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);

            int padding = 2;

            int width = (int)Math.Ceiling(x2) + padding;
            int height = (int)Math.Ceiling(y2) + padding;

            return (width, height);
        }
        private static void ThrowIfGhostscriptCouldNotStart(int exitCode)
        {
            // 0xC0000135 STATUS_DLL_NOT_FOUND / 0xC000007B STATUS_INVALID_IMAGE_FORMAT
            if (exitCode == unchecked((int)0xC0000135) || exitCode == unchecked((int)0xC000007B))
            {
                throw new Exception(
                    "Ghostscript could not be started because required system libraries are missing. " +
                    "Make sure the files vcruntime140.dll, vcruntime140_1.dll and msvcp140.dll are present in the 'External programs' folder, " +
                    "or install the Microsoft Visual C++ Redistributable (x64): https://aka.ms/vs/17/release/vc_redist.x64.exe");
            }
        }

        private async Task RunGhostscriptAsync(string exeFilePath, string arguments)
        {
            var errorOutput = new StringBuilder();

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = exeFilePath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                },
                EnableRaisingEvents = true
            };

            process.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null)
                    lock (errorOutput) errorOutput.AppendLine(e.Data);
            };

            process.Start();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync();
            var exitCode = process.ExitCode;

            process.Dispose();

            ThrowIfGhostscriptCouldNotStart(exitCode);

            if (exitCode != 0)
            {
                throw new Exception(
                    $"Ghostscript exited with an error (code {exitCode}): {errorOutput}");
            }
        }

        public void DeleteResults(string fullSetFolderPath, string clumppConfigurationName, string configurationName)
        {
            var fullResultsFolderPath = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName, configurationName, DISTRUCT_RESULTS_FOLDER_NAME);
            if (_directoryService.IsDirectoryExist(fullResultsFolderPath) && !_directoryService.IsDirectoryEmpty(fullResultsFolderPath))
            {
                foreach (var file in Directory.GetFiles(fullResultsFolderPath))
                {
                    try { File.Delete(file); }
                    catch { /* ignore delete errors */ }
                }
            }
        }
    }
}
