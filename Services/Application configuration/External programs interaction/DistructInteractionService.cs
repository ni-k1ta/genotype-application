using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Models;
using GenotypeApplication.Models.Distruct;
using GenotypeApplication.Services.Application_configuration.Logger;
using GenotypeApplication.Services.Set;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using static GenotypeApplication.Constants.DistructConstants;

namespace GenotypeApplication.Services.Application_configuration.External_program_interaction
{
    public class DistructInteractionService : ExternalProgramServiceBase
    {
        private const string GHOSTSCRIPT_EXECUTABLE_FILE_NAME = "gswin64c.exe";
        private const string PREVIEW_FOLDER_NAME = "tmp";
        public const string EXPORT_FOLDER_NAME = "Exported";

        private static readonly Regex ResultFileRegex = new(@"^K(\d+)\.ps$", RegexOptions.Compiled);
        private static readonly Regex KFilePrefixRegex = new(@"^K(\d+)\.", RegexOptions.Compiled);

        public DistructInteractionService(IDirectoryService directoryService, IFileService fileService, ProgramLogger logger)
            : base(directoryService, fileService, logger) { }

        #region Paths

        public static string GetConfigurationFolderPath(string fullSetFolderPath, string clumppConfigurationName, string configurationName) =>
            Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName, configurationName);

        public static string GetResultsFolderPath(string fullSetFolderPath, string clumppConfigurationName, string configurationName) =>
            Path.Combine(GetConfigurationFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName), DISTRUCT_RESULTS_FOLDER_NAME);

        public static string GetDefaultExportFolderPath(string fullSetFolderPath, string clumppConfigurationName, string configurationName) =>
            Path.Combine(GetResultsFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName), EXPORT_FOLDER_NAME);

        private static string GhostscriptPath => Path.Combine(PathConstants.EXTERNAL_PROGRAMS_DEFAULT_FOLDER_PATH, GHOSTSCRIPT_EXECUTABLE_FILE_NAME);
        private static string DistructPath => Path.Combine(PathConstants.EXTERNAL_PROGRAMS_DEFAULT_FOLDER_PATH, DISTRUCT_EXECUTABLE_FILE_NAME);

        #endregion

        #region Configurations

        public void PrepareDistructDirectory(string fullCurrentSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            Directory.CreateDirectory(Path.Combine(fullCurrentSetFolderPath, DISTRUCT_FOLDER_NAME));
        }

        /// <summary>
        /// Writes the parameter file of the configuration, copies the optional input files (labels, cluster
        /// permutation file) into its "Optional" folder and stores the cluster colors.
        /// </summary>
        public async Task PrepareConfiguration(string fullCurrentSetFolderPath, string clumppConfigurationName, DistructConfigurationModel configurationModel, string clustPermFilePath, DistructColorSettings? colorSettings = null)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(clumppConfigurationName);
            ArgumentNullException.ThrowIfNull(configurationModel);

            var fullDistructFolderPath = Path.Combine(fullCurrentSetFolderPath, DISTRUCT_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(fullDistructFolderPath))
                throw new DirectoryNotFoundException($"The directory {fullDistructFolderPath} does not exist.");

            var configurationFolder = GetConfigurationFolderPath(fullCurrentSetFolderPath, clumppConfigurationName, configurationModel.ParametersName);
            Directory.CreateDirectory(configurationFolder);

            configurationModel.INFILE_LABEL_ATOP = CopyOptionalFile(configurationFolder, configurationModel.INFILE_LABEL_ATOP);
            configurationModel.INFILE_LABEL_BELOW = CopyOptionalFile(configurationFolder, configurationModel.INFILE_LABEL_BELOW);
            var clustPermRelativePath = CopyOptionalFile(configurationFolder, clustPermFilePath);

            var lines = DefineParameterModelConverter.GetFormatedLines(configurationModel, "#define").ToList();
            await _fileService.WriteAllLinesAsync(Path.Combine(configurationFolder, configurationModel.ParametersName), lines);

            var colors = colorSettings?.Clone() ?? new DistructColorSettings();
            colors.ClustPermFileName = string.IsNullOrEmpty(clustPermRelativePath) ? null : Path.GetFileName(clustPermRelativePath);
            SaveColorSettings(configurationFolder, colors);
        }

        /// <summary>
        /// Copies an optional input file into the "Optional" folder of the configuration and returns its path
        /// relative to the configuration folder. Paths that already point there (saved configurations) are kept.
        /// </summary>
        private string CopyOptionalFile(string configurationFolder, string? filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return string.Empty;

            var sourcePath = Path.IsPathRooted(filePath) ? filePath : Path.Combine(configurationFolder, filePath);
            var fileName = Path.GetFileName(sourcePath);
            var targetPath = Path.Combine(configurationFolder, DISTRUCT_OPTIONAL_FOLDER_NAME, fileName);

            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                _fileService.CopyFile(sourcePath, targetPath);
            }
            else if (!File.Exists(targetPath))
            {
                throw new FileNotFoundException($"Optional file \"{fileName}\" was not found.", targetPath);
            }

            return Path.Combine(DISTRUCT_OPTIONAL_FOLDER_NAME, fileName);
        }

        public static DistructColorSettings LoadColorSettings(string configurationFolder)
        {
            var path = Path.Combine(configurationFolder, DISTRUCT_COLORS_FILE_NAME);
            if (!File.Exists(path)) return new DistructColorSettings();

            try
            {
                return JsonSerializer.Deserialize<DistructColorSettings>(File.ReadAllText(path)) ?? new DistructColorSettings();
            }
            catch (Exception) { return new DistructColorSettings(); }
        }

        private static void SaveColorSettings(string configurationFolder, DistructColorSettings settings)
        {
            File.WriteAllText(
                Path.Combine(configurationFolder, DISTRUCT_COLORS_FILE_NAME),
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }

        /// <summary>Full path of the stored cluster permutation file of a configuration, or empty string.</summary>
        public static string GetStoredClustPermFilePath(string configurationFolder, DistructColorSettings settings)
        {
            if (string.IsNullOrWhiteSpace(settings.ClustPermFileName)) return string.Empty;
            var path = Path.Combine(configurationFolder, DISTRUCT_OPTIONAL_FOLDER_NAME, settings.ClustPermFileName);
            return File.Exists(path) ? path : string.Empty;
        }

        public async Task<List<DistructConfigurationModel>> LoadConfigurationsListAsync(string fullSetFolderPath, string clumppConfigurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            var folderWithConfigurations = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME, clumppConfigurationName);
            if (!_directoryService.IsDirectoryExist(folderWithConfigurations)) return new List<DistructConfigurationModel>();

            var configurations = new List<DistructConfigurationModel>();

            foreach (var configurationFolder in Directory.EnumerateDirectories(folderWithConfigurations))
            {
                var configurationName = Path.GetFileName(configurationFolder);
                if (configurationName.StartsWith('.')) continue;

                var (configuration, _, _) = await LoadConfigurationAsync(fullSetFolderPath, clumppConfigurationName, configurationName);
                configurations.Add(configuration);
            }

            return configurations;
        }

        public async Task<(DistructConfigurationModel configuration, int kFrom, int kTo)> LoadConfigurationAsync(string fullSetFolderPath, string clumppConfigurationName, string configurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            var configurationFolder = GetConfigurationFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName);

            var configurationModel = new DistructConfigurationModel();
            var parameterLines = await _fileService.ReadAllLinesAsync(Path.Combine(configurationFolder, configurationName));
            DefineParameterModelConverter.PopulateModelFromLines(configurationModel, parameterLines, "#define");
            configurationModel.ParametersName = configurationName;

            int kMin = 0, kMax = 0;
            var resultsPath = Path.Combine(configurationFolder, DISTRUCT_RESULTS_FOLDER_NAME);

            if (Directory.Exists(resultsPath))
            {
                var ks = Directory.EnumerateFiles(resultsPath)
                    .Where(f => new FileInfo(f).Length > 0)
                    .Select(f => ResultFileRegex.Match(Path.GetFileName(f)))
                    .Where(m => m.Success)
                    .Select(m => int.Parse(m.Groups[1].Value))
                    .ToList();

                if (ks.Count > 0)
                {
                    kMin = ks.Min();
                    kMax = ks.Max();
                }
            }

            return (configurationModel, kMin, kMax);
        }

        public async Task RenameConfiguration(string fullCurrentSetFolderPath, string clumppConfigurationName, string oldConfigurationName, string newConfigurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(clumppConfigurationName);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(oldConfigurationName);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(newConfigurationName);

            if (string.Equals(oldConfigurationName, newConfigurationName, StringComparison.OrdinalIgnoreCase)) return;

            var oldPath = GetConfigurationFolderPath(fullCurrentSetFolderPath, clumppConfigurationName, oldConfigurationName);
            var newPath = GetConfigurationFolderPath(fullCurrentSetFolderPath, clumppConfigurationName, newConfigurationName);

            if (!Directory.Exists(oldPath)) throw new DirectoryNotFoundException($"Configuration was not found: {oldPath}");
            if (Directory.Exists(newPath)) throw new IOException($"Configuration with the name {newConfigurationName} already exists.");

            Directory.Move(oldPath, newPath);

            var oldParametersFile = Path.Combine(newPath, oldConfigurationName);
            if (File.Exists(oldParametersFile))
            {
                var configurationModel = new DistructConfigurationModel();
                DefineParameterModelConverter.PopulateModelFromLines(configurationModel, await _fileService.ReadAllLinesAsync(oldParametersFile), "#define");
                configurationModel.ParametersName = newConfigurationName;

                await _fileService.WriteAllLinesAsync(Path.Combine(newPath, newConfigurationName), DefineParameterModelConverter.GetFormatedLines(configurationModel, "#define").ToList());
                _fileService.DeleteFile(oldParametersFile);
            }
        }

        public bool IsConfigurationExist(string fullCurrentSetFolderPath, string clumppConfigurationName, string configurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            return _directoryService.IsDirectoryExist(GetConfigurationFolderPath(fullCurrentSetFolderPath, clumppConfigurationName, configurationName));
        }

        public void DeleteResults(string fullSetFolderPath, string clumppConfigurationName, string configurationName)
        {
            var resultsFolder = GetResultsFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName);
            if (!Directory.Exists(resultsFolder)) return;

            // exported images are kept
            foreach (var file in Directory.GetFiles(resultsFolder))
            {
                try { File.Delete(file); }
                catch (Exception) { /* ignore delete errors */ }
            }
        }

        /// <summary>Removes the results of all Distruct configurations of the set (configurations are kept).</summary>
        public void DeleteAllResults(string fullSetFolderPath)
        {
            var distructFolder = Path.Combine(fullSetFolderPath, DISTRUCT_FOLDER_NAME);
            if (!Directory.Exists(distructFolder)) return;

            foreach (var resultsFolder in Directory.EnumerateDirectories(distructFolder, DISTRUCT_RESULTS_FOLDER_NAME, SearchOption.AllDirectories))
                _directoryService.DeleteDirectory(resultsFolder);
        }

        #endregion

        #region Execution

        private record DistructJob(int K, string ParametersFileName, string InputFilePopqPath, string InputFileIndvqPath, string OutFilePath);

        private static DistructJob CreateJob(int k, string configurationName, string clumppConfigurationName, string outputFolderName)
        {
            var clumppResults = Path.Combine("..", "..", "..", CLUMPPConstants.CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPPConstants.CLUMPP_RESULTS_FOLDER_NAME);
            return new DistructJob(
                k,
                configurationName,
                Path.Combine(clumppResults, $"K{k}.popq"),
                Path.Combine(clumppResults, $"K{k}.indq"),
                Path.Combine(outputFolderName, $"K{k}.ps"));
        }

        private static string BuildArguments(DistructJob job, string clustPermRelativePath) =>
            $"-d \"{job.ParametersFileName}\" -K {job.K} -p \"{job.InputFilePopqPath}\" -i \"{job.InputFileIndvqPath}\" -o \"{job.OutFilePath}\"" +
            (string.IsNullOrWhiteSpace(clustPermRelativePath) ? string.Empty : $" -c \"{clustPermRelativePath}\"");

        private void EnsureCLUMPPResults(string fullSetFolderPath, string clumppConfigurationName)
        {
            var clumppResults = Path.Combine(fullSetFolderPath, CLUMPPConstants.CLUMPP_FOLDER_NAME, clumppConfigurationName, CLUMPPConstants.CLUMPP_RESULTS_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(clumppResults) || _directoryService.IsDirectoryEmpty(clumppResults))
                throw new FileNotFoundException("CLUMPP results were not found.");
        }

        /// <summary>
        /// Writes the colors of the clusters 1..K into a Distruct permutation file and returns its path relative to
        /// <paramref name="workingDirectory"/>. Returns empty string when no colors are configured (Distruct defaults are used).
        /// </summary>
        private static string PrepareClustPermFile(string workingDirectory, string folderName, string clustPermFilePath, IReadOnlyCollection<ClusterColorItem>? clusterColors, int k, bool isGrayscale)
        {
            if (!string.IsNullOrWhiteSpace(clustPermFilePath))
                return Path.GetRelativePath(workingDirectory, Path.IsPathRooted(clustPermFilePath) ? clustPermFilePath : Path.Combine(workingDirectory, clustPermFilePath));

            if (clusterColors == null || clusterColors.Count == 0) return string.Empty;

            var sb = new StringBuilder();
            foreach (var item in clusterColors.Where(i => i.ClusterIndex <= k))
            {
                sb.AppendLine(isGrayscale
                    ? $"{item.ClusterIndex} {item.GrayscaleValue.ToString("F3", CultureInfo.InvariantCulture)}"
                    : $"{item.ClusterIndex} {item.ColorName}");
            }

            var folder = Path.Combine(workingDirectory, folderName);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, $"clust_k{k}.perm"), sb.ToString());

            return Path.Combine(folderName, $"clust_k{k}.perm");
        }

        public async Task StartExecution(string configurationName, int kFrom, int kTo, string fullSetFolderPath, string clumppConfigurationName, string clustPermFilePath, IReadOnlyCollection<ClusterColorItem>? clusterColors, bool isGrayscale, int coresCount)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(clumppConfigurationName);

            if (kFrom > kTo)
                throw new ArgumentException($"kFrom ({kFrom}) must be <= kTo ({kTo}).");

            EnsureCLUMPPResults(fullSetFolderPath, clumppConfigurationName);

            var configurationFolder = GetConfigurationFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName);
            if (!_directoryService.IsDirectoryExist(configurationFolder))
                throw new DirectoryNotFoundException($"The directory {configurationFolder} does not exist.");

            if (!File.Exists(DistructPath)) throw new FileNotFoundException("Distruct executable file not found.", DistructPath);

            var resultsFolder = Path.Combine(configurationFolder, DISTRUCT_RESULTS_FOLDER_NAME);
            var colorsSnapshot = clusterColors?.ToList();

            await ExecuteAsync(async token =>
            {
                Directory.CreateDirectory(resultsFolder);

                // results of K values outside the new range
                var validK = Enumerable.Range(kFrom, kTo - kFrom + 1).ToHashSet();
                foreach (var file in Directory.GetFiles(resultsFolder))
                {
                    var match = KFilePrefixRegex.Match(Path.GetFileName(file));
                    if (match.Success && !validK.Contains(int.Parse(match.Groups[1].Value)))
                        File.Delete(file);
                }

                var jobs = Enumerable.Range(kFrom, kTo - kFrom + 1)
                    .Select(k => CreateJob(k, configurationName, clumppConfigurationName, DISTRUCT_RESULTS_FOLDER_NAME))
                    .ToList();

                await RunUnitsAsync(
                    jobs,
                    job => $"K={job.K}",
                    coresCount,
                    async (job, context) =>
                    {
                        var clustPerm = PrepareClustPermFile(configurationFolder, DISTRUCT_CLUST_PERM_FOLDER, clustPermFilePath, colorsSnapshot, job.K, isGrayscale);
                        await RunDistructAsync(job, configurationFolder, clustPerm, context.Logger, context.CancellationToken);
                    },
                    token);
            });
        }

        private static async Task RunDistructAsync(DistructJob job, string workingDirectory, string clustPermRelativePath, ProgramLogger? logger, CancellationToken token)
        {
            var unitTag = $"[K={job.K}]";
            var fullOutFilePath = Path.Combine(workingDirectory, job.OutFilePath);
            if (File.Exists(fullOutFilePath)) File.Delete(fullOutFilePath);

            await ExternalProcessRunner.RunAsync(
                DistructPath,
                BuildArguments(job, clustPermRelativePath),
                workingDirectory,
                line =>
                {
                    if (line.StartsWith("Warning", StringComparison.OrdinalIgnoreCase) &&
                        !line.Contains("could not open file  of permutations and colors", StringComparison.OrdinalIgnoreCase))
                        logger?.Warning($"{unitTag} {line}");
                    else
                        logger?.Info($"{unitTag} {line}");
                },
                line => logger?.Error($"{unitTag} {line}"),
                token);

            // Distruct returns a non-zero exit code even on success and leaves an empty .ps file on failure,
            // so the result is judged by the output file only
            if (!File.Exists(fullOutFilePath) || new FileInfo(fullOutFilePath).Length == 0)
            {
                logger?.Error($"{unitTag} Distruct did not produce the output file.");
                throw new InvalidOperationException($"Distruct did not produce results for K={job.K}.");
            }
        }

        #endregion

        #region Preview and export

        public async Task GeneratePreviewsForRangeAsync(
            string fullSetFolderPath,
            string clumppConfigurationName,
            string configurationName,
            int kFrom,
            int kTo,
            string clustPermFilePath,
            IReadOnlyCollection<ClusterColorItem>? clusterColors,
            bool isGrayscale,
            IProgress<PreviewItem> progress,
            CancellationToken cancellationToken)
        {
            if (kFrom > kTo)
                throw new ArgumentException($"kFrom ({kFrom}) must be <= kTo ({kTo}).");

            if (!string.IsNullOrWhiteSpace(clustPermFilePath) && !File.Exists(clustPermFilePath))
                throw new FileNotFoundException("ClustPerm file was not found.", clustPermFilePath);

            EnsureCLUMPPResults(fullSetFolderPath, clumppConfigurationName);

            if (!File.Exists(DistructPath)) throw new FileNotFoundException("Distruct executable file not found.", DistructPath);
            if (!File.Exists(GhostscriptPath)) throw new FileNotFoundException("Ghostscript executable file not found.", GhostscriptPath);

            var configurationFolder = GetConfigurationFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName);
            var previewFolder = Path.Combine(configurationFolder, PREVIEW_FOLDER_NAME);
            Directory.CreateDirectory(previewFolder);

            try
            {
                for (int k = kFrom; k <= kTo; k++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var job = CreateJob(k, configurationName, clumppConfigurationName, PREVIEW_FOLDER_NAME);
                    var clustPerm = PrepareClustPermFile(configurationFolder, PREVIEW_FOLDER_NAME, clustPermFilePath, clusterColors, k, isGrayscale);

                    await RunDistructAsync(job, configurationFolder, clustPerm, null, cancellationToken);

                    var psFilePath = Path.Combine(configurationFolder, job.OutFilePath);
                    var pngFilePath = Path.ChangeExtension(psFilePath, FormatMap.Get(OutputFormat.Png).Extension);
                    await ConvertAsync(psFilePath, pngFilePath, OutputFormat.Png, cancellationToken);

                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    bitmap.UriSource = new Uri(pngFilePath);
                    bitmap.EndInit();
                    bitmap.Freeze();

                    progress?.Report(new PreviewItem { K = k, Image = bitmap });
                }
            }
            finally
            {
                _directoryService.DeleteDirectory(previewFolder);
            }
        }

        /// <summary>
        /// Converts the results of the given K values into the selected formats and returns the output folder.
        /// </summary>
        public async Task<string> ExportResultsAsync(string fullSetFolderPath, string clumppConfigurationName, string configurationName, OutputFormat formats, IEnumerable<int> ks, string? outputFolderPath = null)
        {
            if (!File.Exists(GhostscriptPath)) throw new FileNotFoundException("Ghostscript executable file not found.", GhostscriptPath);

            var resultsFolder = GetResultsFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName);
            outputFolderPath = string.IsNullOrWhiteSpace(outputFolderPath)
                ? GetDefaultExportFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName)
                : outputFolderPath;

            Directory.CreateDirectory(outputFolderPath);

            foreach (var k in ks)
            {
                var inputFilePath = Path.Combine(resultsFolder, $"K{k}.ps");
                if (!File.Exists(inputFilePath)) throw new FileNotFoundException($"Distruct result for K={k} was not found.", inputFilePath);

                foreach (OutputFormat format in Enum.GetValues<OutputFormat>())
                {
                    if (format == OutputFormat.None || !formats.HasFlag(format)) continue;

                    // files of different configurations may be exported into the same folder
                    var outputFileName = $"{clumppConfigurationName}_{configurationName}_K{k}{FormatMap.Get(format).Extension}";
                    await ConvertAsync(inputFilePath, Path.Combine(outputFolderPath, outputFileName), format, CancellationToken.None);
                }
            }

            return outputFolderPath;
        }

        private static async Task ConvertAsync(string inputFilePath, string outputFilePath, OutputFormat format, CancellationToken cancellationToken)
        {
            var (width, height) = await GetBoundingBoxAsync(inputFilePath, cancellationToken);
            var settings = FormatMap.Get(format);

            var args = new List<string>
            {
                "-dNOPAUSE",
                "-dBATCH",
                "-dSAFER",
                $"-sDEVICE={settings.Device}",
                $"-sOutputFile=\"{outputFilePath}\"",
                $"-dDEVICEWIDTHPOINTS={width}",
                $"-dDEVICEHEIGHTPOINTS={height}",
                "-dFIXEDMEDIA"
            };

            if (settings.Device == "pdfwrite") args.Add("-dAutoRotatePages=/None");
            if (settings.NeedsResolution) args.Add("-r300");
            args.Add($"\"{inputFilePath}\"");

            var result = await ExternalProcessRunner.RunAndCaptureAsync(GhostscriptPath, string.Join(" ", args), null, cancellationToken);
            ThrowIfGhostscriptCouldNotStart(result.ExitCode);

            if (result.ExitCode != 0)
                throw new Exception($"Ghostscript exited with an error (code {result.ExitCode}): {result.StandardError}");
        }

        private static async Task<(int Width, int Height)> GetBoundingBoxAsync(string inputFilePath, CancellationToken cancellationToken)
        {
            var result = await ExternalProcessRunner.RunAndCaptureAsync(
                GhostscriptPath,
                $"-dNOPAUSE -dBATCH -dSAFER -sDEVICE=bbox \"{inputFilePath}\"",
                null,
                cancellationToken);

            ThrowIfGhostscriptCouldNotStart(result.ExitCode);

            var output = result.StandardError;
            var match = Regex.Match(output, @"%%HiResBoundingBox:\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)");
            if (!match.Success)
                match = Regex.Match(output, @"%%BoundingBox:\s+(-?\d+)\s+(-?\d+)\s+(-?\d+)\s+(-?\d+)");

            if (!match.Success)
                throw new Exception($"Failed to read the PostScript file: {Path.GetFileName(inputFilePath)}. The file may be empty or corrupted.");

            double x2 = double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            double y2 = double.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);

            const int padding = 2;
            return ((int)Math.Ceiling(x2) + padding, (int)Math.Ceiling(y2) + padding);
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

        #endregion
    }
}
