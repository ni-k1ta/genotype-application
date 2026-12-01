using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Models.Structure;
using GenotypeApplication.Services.Application_configuration.Logger;
using GenotypeApplication.Services.Set;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GenotypeApplication.Services.Application_configuration.External_program_interaction
{
    public class StructureInteractionService : ExternalProgramServiceBase
    {
        private const string STRUCTURE_FOLDER_NAME = StructureConstants.STRUCTURE_FOLDER_NAME;
        private const string STRUCTURE_EXECUTABLE_FILE_NAME = StructureConstants.STRUCTURE_EXECUTABLE_FILE_NAME;
        private const string STRUCTURE_MAINPARAMETERS_FILE_NAME = StructureConstants.STRUCTURE_MAINPARAMETERS_FILE_NAME;
        private const string STRUCTURE_EXTRAPARAMETERS_FILE_NAME = StructureConstants.STRUCTURE_EXTRAPARAMETERS_FILE_NAME;
        private const string STRUCTURE_RESULTS_FOLDER_NAME = StructureConstants.STRUCTURE_RESULTS_FOLDER_NAME;
        private const string STRUCTURE_OUTPUT_FILE_DEFAULT_NAME = StructureConstants.STRUCTURE_OUTPUT_FILE_DEFAULT_NAME;
        private const string STRUCTURE_RUN_SETTINGS_FILE_NAME = StructureConstants.STRUCTURE_RUN_SETTINGS_FILE_NAME;

        // the last section of a complete result file
        private const string RESULT_FILE_END_MARKER = "[STRAT parameters]";
        private const string RESULT_FILE_PARAMETERS_MARKER = "Values of parameters used in structure:";

        // parameters that legitimately differ between runs, are derived by Structure or are checked separately
        // (every run gets its own seed; UPDATEFREQ=0 means "computed by Structure")
        private static readonly HashSet<string> IgnoredParameters = new(StringComparer.OrdinalIgnoreCase)
        {
            "OUTFILE", "INFILE", "DATAFILE", "SEED", "RANDOMIZE", "MAXPOPS", "UPDATEFREQ"
        };

        private static readonly Regex ResultFileRegex = new(@"^outfile_K(\d+)-i(\d+)_f$", RegexOptions.Compiled);
        private static readonly Regex ResultFilePrefixRegex = new(@"^outfile_K(\d+)-i(\d+)", RegexOptions.Compiled);

        public StructureInteractionService(IDirectoryService directoryService, IFileService fileService, ProgramLogger logger)
            : base(directoryService, fileService, logger) { }

        public record RunSettings(int KFrom, int KTo, int Iterations);

        /// <summary>State of the results of a set: how many of the planned runs (K x iteration) are complete.</summary>
        public record ResultsState(int CompletedUnits, int TotalUnits)
        {
            public bool IsComplete => TotalUnits > 0 && CompletedUnits == TotalUnits;
            public bool IsPartial => CompletedUnits > 0 && CompletedUnits < TotalUnits;
        }

        #region Set preparation

        public void PrepareStructureDirectory(string fullCurrentSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            Directory.CreateDirectory(Path.Combine(fullCurrentSetFolderPath, STRUCTURE_FOLDER_NAME));
        }

        public void PrepareInputDataFile(string fullCurrentSetFolderPath, string dataFileFullPath, string? savedDataFileFullPath = null)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(dataFileFullPath);

            var fullStructureFolderPath = GetExistingStructureFolder(fullCurrentSetFolderPath);
            var targetPath = Path.Combine(fullStructureFolderPath, Path.GetFileName(dataFileFullPath));

            if (!string.IsNullOrWhiteSpace(savedDataFileFullPath))
            {
                var savedPath = Path.Combine(fullStructureFolderPath, Path.GetFileName(savedDataFileFullPath));
                if (!IsSamePath(savedPath, targetPath) && !IsSamePath(savedPath, dataFileFullPath))
                    _fileService.DeleteFile(savedPath);
            }

            if (!IsSamePath(dataFileFullPath, targetPath))
                _fileService.CopyFile(dataFileFullPath, targetPath);
        }

        public async Task PrepareParameterFiles(string fullCurrentSetFolderPath, DataFileFormatModel dataFileFormatModel, StructureMainParametersModel structureMainParametersModel, StructureExtraParametersModel structureExtraParametersModel)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNull(dataFileFormatModel);
            ArgumentNullException.ThrowIfNull(structureMainParametersModel);
            ArgumentNullException.ThrowIfNull(structureExtraParametersModel);

            var mainLines = DefineParameterModelConverter.GetFormatedLines(dataFileFormatModel, "#define")
                .Concat(DefineParameterModelConverter.GetFormatedLines(structureMainParametersModel, "#define"))
                .ToList();
            var extraLines = DefineParameterModelConverter.GetFormatedLines(structureExtraParametersModel, "#define").ToList();

            var fullStructureFolderPath = GetExistingStructureFolder(fullCurrentSetFolderPath);

            await _fileService.WriteAllLinesAsync(Path.Combine(fullStructureFolderPath, STRUCTURE_MAINPARAMETERS_FILE_NAME), mainLines);
            await _fileService.WriteAllLinesAsync(Path.Combine(fullStructureFolderPath, STRUCTURE_EXTRAPARAMETERS_FILE_NAME), extraLines);
        }

        #endregion

        #region Loading

        public async Task<(DataFileFormatModel dataFileFormatModel, StructureMainParametersModel mainParametersModel, StructureExtraParametersModel extraParametersModel, string fullInputFilePath, int kStart, int kEnd, int iterations)> LoadConfiguration(string fullSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            var fullStructureFolderPath = Path.Combine(fullSetFolderPath, STRUCTURE_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(fullStructureFolderPath))
                throw new DirectoryNotFoundException($"Structure folder \"{fullStructureFolderPath}\" was not found.");

            var mainParametersPath = Path.Combine(fullStructureFolderPath, STRUCTURE_MAINPARAMETERS_FILE_NAME);
            var extraParametersPath = Path.Combine(fullStructureFolderPath, STRUCTURE_EXTRAPARAMETERS_FILE_NAME);
            if (!File.Exists(mainParametersPath) || !File.Exists(extraParametersPath))
                throw new FileNotFoundException($"Structure parameter files were not found by path \"{fullStructureFolderPath}\".");

            var mainParametersLines = await _fileService.ReadAllLinesAsync(mainParametersPath);
            var extraParametersLines = await _fileService.ReadAllLinesAsync(extraParametersPath);

            DataFileFormatModel dataFileFormatModel = new();
            StructureMainParametersModel structureMainParametersModel = new();
            StructureExtraParametersModel structureExtraParametersModel = new();

            DefineParameterModelConverter.PopulateModelFromLines(dataFileFormatModel, mainParametersLines, "#define");
            DefineParameterModelConverter.PopulateModelFromLines(structureMainParametersModel, mainParametersLines, "#define");
            DefineParameterModelConverter.PopulateModelFromLines(structureExtraParametersModel, extraParametersLines, "#define");

            var inputFileName = Directory.GetFiles(fullStructureFolderPath)
                .Select(Path.GetFileName)
                .FirstOrDefault(name => string.Equals(name, structureMainParametersModel.INFILE, StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrEmpty(inputFileName))
                throw new FileNotFoundException($"Input data file was not found in structure folder \"{fullStructureFolderPath}\".");

            var (kStart, kEnd, iterations) = LoadRunSettings(fullSetFolderPath) is { } settings
                ? (settings.KFrom, settings.KTo, settings.Iterations)
                : GetRangeFromResultFiles(fullStructureFolderPath);

            return (dataFileFormatModel, structureMainParametersModel, structureExtraParametersModel, Path.Combine(fullStructureFolderPath, inputFileName), kStart, kEnd, iterations);
        }

        /// <summary>The K range and number of iterations of the last started run (null for projects created before version 2.0).</summary>
        public RunSettings? LoadRunSettings(string fullSetFolderPath)
        {
            var path = Path.Combine(fullSetFolderPath, STRUCTURE_FOLDER_NAME, STRUCTURE_RUN_SETTINGS_FILE_NAME);
            if (!File.Exists(path)) return null;

            try
            {
                var settings = JsonSerializer.Deserialize<RunSettings>(File.ReadAllText(path));
                return settings is { KFrom: > 0, KTo: > 0, Iterations: > 0 } && settings.KFrom <= settings.KTo ? settings : null;
            }
            catch (Exception) { return null; }
        }

        private void SaveRunSettings(string fullSetFolderPath, RunSettings settings)
        {
            var path = Path.Combine(fullSetFolderPath, STRUCTURE_FOLDER_NAME, STRUCTURE_RUN_SETTINGS_FILE_NAME);
            File.WriteAllText(path, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }

        // fallback for projects without run settings: the range is derived from complete result files
        private static (int kStart, int kEnd, int iterations) GetRangeFromResultFiles(string fullStructureFolderPath)
        {
            var resultsFolder = Path.Combine(fullStructureFolderPath, STRUCTURE_RESULTS_FOLDER_NAME);
            if (!Directory.Exists(resultsFolder)) return (0, 0, 0);

            int iterations = 0, kStart = int.MaxValue, kEnd = 0;

            foreach (var filePath in Directory.EnumerateFiles(resultsFolder))
            {
                var match = ResultFileRegex.Match(Path.GetFileName(filePath));
                if (!match.Success || !IsResultFileComplete(filePath)) continue;

                int k = int.Parse(match.Groups[1].Value);
                int i = int.Parse(match.Groups[2].Value);

                iterations = Math.Max(iterations, i);
                kStart = Math.Min(kStart, k);
                kEnd = Math.Max(kEnd, k);
            }

            return kEnd == 0 ? (0, 0, 0) : (kStart, kEnd, iterations);
        }

        #endregion

        #region Results state

        /// <summary>
        /// Determines which runs of the given range are complete: the result file exists, was written to the end
        /// (Structure writes it only after the run finishes) and was computed with the current parameters.
        /// </summary>
        public HashSet<(int k, int iteration)> GetCompletedUnits(string fullSetFolderPath, int kFrom, int kTo, int iterations)
        {
            var completed = new HashSet<(int, int)>();

            var fullStructureFolderPath = Path.Combine(fullSetFolderPath, STRUCTURE_FOLDER_NAME);
            var resultsFolder = Path.Combine(fullStructureFolderPath, STRUCTURE_RESULTS_FOLDER_NAME);
            if (!Directory.Exists(resultsFolder)) return completed;

            var currentParameters = ReadCurrentParameters(fullStructureFolderPath);

            for (int k = kFrom; k <= kTo; k++)
            {
                for (int i = 1; i <= iterations; i++)
                {
                    var filePath = Path.Combine(resultsFolder, $"{STRUCTURE_OUTPUT_FILE_DEFAULT_NAME}K{k}-i{i}_f");
                    if (IsResultFileValid(filePath, k, currentParameters))
                        completed.Add((k, i));
                }
            }

            return completed;
        }

        public ResultsState GetResultsState(string fullSetFolderPath, int kFrom, int kTo, int iterations)
        {
            if (kFrom <= 0 || kTo < kFrom || iterations <= 0) return new ResultsState(0, 0);

            var completed = GetCompletedUnits(fullSetFolderPath, kFrom, kTo, iterations);
            return new ResultsState(completed.Count, (kTo - kFrom + 1) * iterations);
        }

        public static bool IsResultFileComplete(string filePath)
        {
            if (!File.Exists(filePath)) return false;

            try
            {
                // the marker is in the last lines of the file - read only its end
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                const int tailLength = 16 * 1024;
                if (stream.Length > tailLength) stream.Seek(-tailLength, SeekOrigin.End);

                using var reader = new StreamReader(stream);
                return reader.ReadToEnd().Contains(RESULT_FILE_END_MARKER, StringComparison.Ordinal);
            }
            catch (IOException) { return false; }
        }

        private bool IsResultFileValid(string filePath, int k, Dictionary<string, string> currentParameters)
        {
            if (!IsResultFileComplete(filePath)) return false;

            var usedParameters = ReadParametersUsedInRun(filePath);
            if (usedParameters == null) return false;

            if (!usedParameters.TryGetValue("MAXPOPS", out var maxPops) || maxPops != k.ToString(CultureInfo.InvariantCulture))
                return false;

            foreach (var (name, value) in currentParameters)
            {
                if (IgnoredParameters.Contains(name)) continue;
                if (!usedParameters.TryGetValue(name, out var usedValue)) continue; // not reported by Structure

                if (!AreValuesEqual(value, usedValue))
                    return false;
            }

            return true;
        }

        private Dictionary<string, string> ReadCurrentParameters(string fullStructureFolderPath)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var fileName in new[] { STRUCTURE_MAINPARAMETERS_FILE_NAME, STRUCTURE_EXTRAPARAMETERS_FILE_NAME })
            {
                var path = Path.Combine(fullStructureFolderPath, fileName);
                if (!File.Exists(path)) continue;

                foreach (var line in File.ReadLines(path))
                {
                    var parts = line.Trim().Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 3 && parts[0] == "#define")
                        result[parts[1]] = parts[2];
                }
            }

            return result;
        }

        /// <summary>Parses the "Values of parameters used in structure" section of a result file.</summary>
        public static Dictionary<string, string>? ReadParametersUsedInRun(string filePath)
        {
            var lines = File.ReadAllLines(filePath);
            var index = Array.FindIndex(lines, l => l.StartsWith(RESULT_FILE_PARAMETERS_MARKER, StringComparison.Ordinal));
            if (index < 0 || index + 1 >= lines.Length) return null;

            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in lines[index + 1].Split(new[] { ',', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = token.Split('=', 2);
                if (pair.Length == 2 && !string.IsNullOrWhiteSpace(pair[0]))
                    result[pair[0].Trim()] = pair[1].Trim();
            }

            return result;
        }

        private static bool AreValuesEqual(string expected, string actual)
        {
            if (double.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) &&
                double.TryParse(actual, NumberStyles.Float, CultureInfo.InvariantCulture, out var b))
            {
                // Structure prints real values rounded (e.g. ALPHA=1.0000)
                return Math.Abs(a - b) <= 1e-4 * Math.Max(1.0, Math.Abs(a));
            }

            return string.Equals(expected.Trim(), actual.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region Execution

        /// <summary>
        /// Runs Structure for every K and iteration of the range. With <paramref name="resume"/> only the runs
        /// without a valid result are computed; otherwise all previous results are removed first.
        /// </summary>
        public async Task StartExecution(int kFrom, int kTo, int iterations, string fullSetFolderPath, int coresCount, bool resume = false)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            if (kFrom <= 0 || kFrom > kTo)
                throw new ArgumentException($"Invalid K range {kFrom}-{kTo}.");
            if (iterations <= 0)
                throw new ArgumentException("iterations must be > 0.");

            var fullStructureFolderPath = GetExistingStructureFolder(fullSetFolderPath);
            var fullResultsFolderPath = Path.Combine(fullStructureFolderPath, STRUCTURE_RESULTS_FOLDER_NAME);

            var executablePath = Path.Combine(PathConstants.EXTERNAL_PROGRAMS_DEFAULT_FOLDER_PATH, STRUCTURE_EXECUTABLE_FILE_NAME);
            if (!File.Exists(executablePath)) throw new FileNotFoundException("Structure executable file not found.", executablePath);

            await ExecuteAsync(async token =>
            {
                var completed = resume
                    ? GetCompletedUnits(fullSetFolderPath, kFrom, kTo, iterations)
                    : new HashSet<(int, int)>();

                if (!resume) DeleteResults(fullSetFolderPath);
                Directory.CreateDirectory(fullResultsFolderPath);

                // results that don't belong to the current run (other K/iterations, incomplete or computed
                // with other parameters) would be mixed into the Structure Harvester input
                foreach (var file in Directory.GetFiles(fullResultsFolderPath))
                {
                    var match = ResultFilePrefixRegex.Match(Path.GetFileName(file));
                    if (!match.Success) continue;

                    var unit = (int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value));
                    if (!completed.Contains(unit))
                        File.Delete(file);
                }

                SaveRunSettings(fullSetFolderPath, new RunSettings(kFrom, kTo, iterations));

                var units = new List<(int k, int iteration)>();
                for (int k = kFrom; k <= kTo; k++)
                    for (int i = 1; i <= iterations; i++)
                        if (!completed.Contains((k, i)))
                            units.Add((k, i));

                if (completed.Count > 0)
                    _logger.Info($"Continuing the interrupted run: {completed.Count} of {completed.Count + units.Count} runs are already complete.");

                var outFilePrefix = Path.Combine(fullResultsFolderPath, STRUCTURE_OUTPUT_FILE_DEFAULT_NAME);
                var seedForUnit = PrepareRunSeeds(fullStructureFolderPath);

                await RunUnitsAsync(
                    units,
                    unit => $"K={unit.k}, i={unit.iteration}",
                    coresCount,
                    (unit, context) => RunSingleProcessAsync(unit.k, unit.iteration, seedForUnit(unit.k, unit.iteration), executablePath, fullStructureFolderPath, outFilePrefix, context),
                    token,
                    alreadyCompletedUnits: completed.Count);
            });
        }

        /// <summary>
        /// With RANDOMIZE=1 Structure takes the seed from the current time, so runs started in the same second
        /// (parallel runs, replicates) would produce identical results. Every run therefore gets its own seed
        /// (passed with -D, which requires RANDOMIZE=0 in a run copy of the extra parameters):
        /// a random one when the user chose RANDOMIZE, otherwise one derived from SEED (reproducible).
        /// </summary>
        private Func<int, int, int> PrepareRunSeeds(string fullStructureFolderPath)
        {
            var extraParametersPath = Path.Combine(fullStructureFolderPath, STRUCTURE_EXTRAPARAMETERS_FILE_NAME);
            var lines = File.ReadAllLines(extraParametersPath);

            var parameters = ReadCurrentParameters(fullStructureFolderPath);
            bool randomize = !parameters.TryGetValue("RANDOMIZE", out var r) || r.Trim() != "0";
            int baseSeed = parameters.TryGetValue("SEED", out var s) && int.TryParse(s, out var parsed) ? parsed : 0;

            var runLines = lines.Where(l => !Regex.IsMatch(l, @"^\s*#define\s+RANDOMIZE\b")).Append("#define RANDOMIZE 0");
            File.WriteAllLines(Path.Combine(fullStructureFolderPath, STRUCTURE_RUN_EXTRAPARAMETERS_FILE_NAME), runLines);

            if (randomize)
                return (_, _) => Random.Shared.Next(1, int.MaxValue);

            return (k, iteration) => (int)((baseSeed + 1000L * k + iteration) % int.MaxValue);
        }

        private const string STRUCTURE_RUN_EXTRAPARAMETERS_FILE_NAME = "extraparams_run";

        private static async Task RunSingleProcessAsync(int k, int iteration, int seed, string executablePath, string workingDirectory, string outFilePrefix, UnitContext context)
        {
            var unitTag = $"[K={k}, i={iteration}]";
            var outFilePath = $"{outFilePrefix}K{k}-i{iteration}";

            context.Logger.Info($"{unitTag} Random seed: {seed}");

            var exitCode = await ExternalProcessRunner.RunAsync(
                executablePath,
                $"-K {k} -e {STRUCTURE_RUN_EXTRAPARAMETERS_FILE_NAME} -D {seed} -o \"{outFilePath}\"",
                workingDirectory,
                line =>
                {
                    context.Logger.Info($"{unitTag} {line}");

                    if (line.Contains("Finished initialization")) context.ReportProgress(33);
                    else if (line.Contains("Final results printed to file")) context.ReportProgress(90);
                },
                line => context.Logger.Error($"{unitTag} {line}"),
                context.CancellationToken);

            if (exitCode != 0 || !IsResultFileComplete(outFilePath + "_f"))
            {
                context.Logger.Error($"Error on {unitTag} step. ExitCode={exitCode}. Execution has been stopped.");
                throw new InvalidOperationException($"Structure failed on K={k}, iteration {iteration} (exit code {exitCode}).");
            }
        }

        public void DeleteResults(string fullCurrentSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            var fullResultsFolderPath = Path.Combine(fullCurrentSetFolderPath, STRUCTURE_FOLDER_NAME, STRUCTURE_RESULTS_FOLDER_NAME);
            _directoryService.DeleteDirectory(fullResultsFolderPath);
        }

        #endregion

        private string GetExistingStructureFolder(string fullSetFolderPath)
        {
            var fullStructureFolderPath = Path.Combine(fullSetFolderPath, STRUCTURE_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(fullStructureFolderPath))
                throw new DirectoryNotFoundException($"The directory {fullStructureFolderPath} does not exist.");
            return fullStructureFolderPath;
        }

        private static bool IsSamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }
}
