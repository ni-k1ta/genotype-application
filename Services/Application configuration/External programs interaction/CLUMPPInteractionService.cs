using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Models.CLUMPP;
using GenotypeApplication.Services.Application_configuration.Logger;
using GenotypeApplication.Services.Set;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace GenotypeApplication.Services.Application_configuration.External_program_interaction
{
    public class CLUMPPInteractionService : ExternalProgramServiceBase
    {
        private const string CLUMPP_EXECUTABLE_FILE_NAME = CLUMPPConstants.CLUMPP_EXECUTABLE_FILE_NAME;
        private const string CLUMPP_FOLDER_NAME = CLUMPPConstants.CLUMPP_FOLDER_NAME;
        private const string CLUMPP_RESULTS_FOLDER_NAME = CLUMPPConstants.CLUMPP_RESULTS_FOLDER_NAME;
        private const string CLUMPP_POP_PARAMFILE_POSTFIX = CLUMPPConstants.CLUMPP_POP_PARAMFILE_POSTFIX;
        private const string CLUMPP_INDV_PARAMFILE_POSTFIX = CLUMPPConstants.CLUMPP_INDV_PARAMFILE_POSTFIX;

        private static readonly Regex ResultFileRegex = new(@"^K(\d+)\.(popq|indq)$", RegexOptions.Compiled);
        private static readonly Regex KFilePrefixRegex = new(@"^K(\d+)[._]", RegexOptions.Compiled);

        public CLUMPPInteractionService(IDirectoryService directoryService, IFileService fileService, ProgramLogger logger)
            : base(directoryService, fileService, logger) { }

        public static string GetHighestValueFileName(int k) => $"K{k}_hv.txt";

        #region Configurations

        public void PrepareCLUMPPDirectory(string fullCurrentSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            Directory.CreateDirectory(Path.Combine(fullCurrentSetFolderPath, CLUMPP_FOLDER_NAME));
        }

        public async Task PrepareConfiguration(string fullCurrentSetFolderPath, CLUMPPConfigurationModel configurationParameters, bool isPop, int popCount, bool isIndv, int indvCount)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNull(configurationParameters);

            var fullCLUMPPFolderPath = Path.Combine(fullCurrentSetFolderPath, CLUMPP_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(fullCLUMPPFolderPath))
                throw new DirectoryNotFoundException($"The directory {fullCLUMPPFolderPath} does not exist.");

            var fullConfigurationFolderPath = Path.Combine(fullCLUMPPFolderPath, configurationParameters.ParametersName);
            Directory.CreateDirectory(fullConfigurationFolderPath);

            var fullConfigurationFilePath = Path.Combine(fullConfigurationFolderPath, configurationParameters.ParametersName);
            var tempConfiguration = new CLUMPPConfigurationModel(configurationParameters);

            if (isIndv)
            {
                tempConfiguration.DATATYPE = false;
                tempConfiguration.C = indvCount;
                tempConfiguration.W = false;
                await _fileService.WriteAllLinesAsync(fullConfigurationFilePath + CLUMPP_INDV_PARAMFILE_POSTFIX, DefineParameterModelConverter.GetFormatedLines(tempConfiguration).ToList());
            }
            if (isPop)
            {
                tempConfiguration.DATATYPE = true;
                tempConfiguration.C = popCount;
                await _fileService.WriteAllLinesAsync(fullConfigurationFilePath + CLUMPP_POP_PARAMFILE_POSTFIX, DefineParameterModelConverter.GetFormatedLines(tempConfiguration).ToList());
            }
        }

        public async Task<List<CLUMPPConfigurationModel>> LoadConfigurationsListAsync(string fullSetFolderPath)
        {
            var fullCLUMPPFolderPath = GetExistingCLUMPPFolder(fullSetFolderPath);

            var configurations = new List<CLUMPPConfigurationModel>();

            foreach (var configurationFolder in Directory.EnumerateDirectories(fullCLUMPPFolderPath))
            {
                var configurationName = Path.GetFileName(configurationFolder);
                // ".units" holds temporary logs
                if (configurationName.StartsWith('.')) continue;

                var (configurationModel, _, _, _, _) = await LoadConfiguration(fullSetFolderPath, configurationName);
                configurations.Add(configurationModel);
            }

            return configurations;
        }

        public async Task<(CLUMPPConfigurationModel configurationModel, bool isPop, bool isIndv, int kStart, int kEnd)> LoadConfiguration(string fullSetFolderPath, string configurationName)
        {
            var fullConfigurationFolderPath = Path.Combine(GetExistingCLUMPPFolder(fullSetFolderPath), configurationName);

            var popParametersFilePath = Path.Combine(fullConfigurationFolderPath, $"{configurationName}{CLUMPP_POP_PARAMFILE_POSTFIX}");
            var indvParametersFilePath = Path.Combine(fullConfigurationFolderPath, $"{configurationName}{CLUMPP_INDV_PARAMFILE_POSTFIX}");

            bool isPop = File.Exists(popParametersFilePath);
            bool isIndv = File.Exists(indvParametersFilePath);

            var configurationModel = new CLUMPPConfigurationModel();

            if (isPop || isIndv)
            {
                var parametersLines = await _fileService.ReadAllLinesAsync(isPop ? popParametersFilePath : indvParametersFilePath);
                DefineParameterModelConverter.PopulateModelFromLines(configurationModel, parametersLines);
            }

            int kMin = 0, kMax = 0;
            var resultsPath = Path.Combine(fullConfigurationFolderPath, CLUMPP_RESULTS_FOLDER_NAME);

            if (Directory.Exists(resultsPath))
            {
                var ks = Directory.EnumerateFiles(resultsPath)
                    .Select(f => ResultFileRegex.Match(Path.GetFileName(f)))
                    .Where(m => m.Success)
                    .Select(m => int.Parse(m.Groups[1].Value))
                    .ToList();

                if (ks.Count > 0)
                {
                    kMin = ks.Min();
                    kMax = ks.Max();
                }

                configurationModel.HasPopResults = Directory.EnumerateFiles(resultsPath, "*.popq").Any();
                configurationModel.HasIndvResults = Directory.EnumerateFiles(resultsPath, "*.indq").Any();
            }

            configurationModel.IsProcessed = kMax > 0;
            configurationModel.ParametersName = configurationName;

            return (configurationModel, isPop, isIndv, kMin, kMax);
        }

        public (bool hasPopResults, bool hasIndvResults) GetResultsType(string fullSetFolderPath, string configurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(configurationName);

            var resultsPath = Path.Combine(GetExistingCLUMPPFolder(fullSetFolderPath), configurationName, CLUMPP_RESULTS_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(resultsPath)) throw new DirectoryNotFoundException($"Results folder \"{resultsPath}\" was not found.");

            return (Directory.EnumerateFiles(resultsPath, "*.popq").Any(), Directory.EnumerateFiles(resultsPath, "*.indq").Any());
        }

        public bool IsConfigurationExist(string fullCurrentSetFolderPath, string configurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            return _directoryService.IsDirectoryExist(Path.Combine(fullCurrentSetFolderPath, CLUMPP_FOLDER_NAME, configurationName));
        }

        public async Task RenameConfiguration(string fullCurrentSetFolderPath, string oldConfigurationName, string newConfigurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(oldConfigurationName);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(newConfigurationName);

            var fullOldConfigurationPath = Path.Combine(fullCurrentSetFolderPath, CLUMPP_FOLDER_NAME, oldConfigurationName);
            var fullNewConfigurationPath = Path.Combine(fullCurrentSetFolderPath, CLUMPP_FOLDER_NAME, newConfigurationName);

            Directory.Move(fullOldConfigurationPath, fullNewConfigurationPath);

            foreach (var postfix in new[] { CLUMPP_POP_PARAMFILE_POSTFIX, CLUMPP_INDV_PARAMFILE_POSTFIX })
            {
                var oldParametersFilePath = Path.Combine(fullNewConfigurationPath, $"{oldConfigurationName}{postfix}");
                if (!File.Exists(oldParametersFilePath)) continue;

                // every parameter file keeps its own DATATYPE and C values
                var configurationModel = new CLUMPPConfigurationModel();
                DefineParameterModelConverter.PopulateModelFromLines(configurationModel, await _fileService.ReadAllLinesAsync(oldParametersFilePath));
                configurationModel.ParametersName = newConfigurationName;

                await _fileService.WriteAllLinesAsync(
                    Path.Combine(fullNewConfigurationPath, $"{newConfigurationName}{postfix}"),
                    DefineParameterModelConverter.GetFormatedLines(configurationModel).ToList());

                _fileService.DeleteFile(oldParametersFilePath);
            }

            var fullDistructPath = Path.Combine(fullCurrentSetFolderPath, DistructConstants.DISTRUCT_FOLDER_NAME, oldConfigurationName);
            if (Directory.Exists(fullDistructPath))
                Directory.Move(fullDistructPath, Path.Combine(fullCurrentSetFolderPath, DistructConstants.DISTRUCT_FOLDER_NAME, newConfigurationName));
        }

        public void DeleteResults(string fullCurrentSetFolderPath, string configurationName)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(configurationName);
            _directoryService.DeleteDirectory(Path.Combine(fullCurrentSetFolderPath, CLUMPP_FOLDER_NAME, configurationName, CLUMPP_RESULTS_FOLDER_NAME));
        }

        /// <summary>Removes the results of all configurations (the configurations themselves are kept).</summary>
        public void DeleteAllResults(string fullCurrentSetFolderPath)
        {
            var clumppFolder = Path.Combine(fullCurrentSetFolderPath, CLUMPP_FOLDER_NAME);
            if (!Directory.Exists(clumppFolder)) return;

            foreach (var configurationFolder in Directory.EnumerateDirectories(clumppFolder))
                _directoryService.DeleteDirectory(Path.Combine(configurationFolder, CLUMPP_RESULTS_FOLDER_NAME));
        }

        #endregion

        #region Execution

        private record CLUMPPJob(int K, string ParametersFileName, string DataType, string InputFilePath, string OutFilePath, string OutMiscfilePath)
        {
            public bool IsPop => DataType == "-p";
        }

        private static List<CLUMPPJob> BuildJobs(int kFrom, int kTo, bool isPop, bool isIndv, string configurationName)
        {
            var jobs = new List<CLUMPPJob>();
            var harvesterResults = Path.Combine("..", "..", StructureHarvesterConstants.STRUCTURE_HARVESTER_FOLDER_NAME, StructureHarvesterConstants.STRUCTURE_HARVESTER_RESULTS_FOLDER_NAME);

            for (int k = kFrom; k <= kTo; k++)
            {
                if (isPop)
                {
                    jobs.Add(new CLUMPPJob(k, configurationName + CLUMPP_POP_PARAMFILE_POSTFIX, "-p",
                        Path.Combine(harvesterResults, $"K{k}.popfile"),
                        Path.Combine(CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.popq"),
                        Path.Combine(CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.popq.miscfile")));
                }

                if (isIndv)
                {
                    jobs.Add(new CLUMPPJob(k, configurationName + CLUMPP_INDV_PARAMFILE_POSTFIX, "-i",
                        Path.Combine(harvesterResults, $"K{k}.indfile"),
                        Path.Combine(CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.indq"),
                        Path.Combine(CLUMPP_RESULTS_FOLDER_NAME, $"K{k}.indq.miscfile")));
                }
            }

            return jobs;
        }

        public async Task StartExecution(string configurationName, bool isPop, bool isIndv, int kFrom, int kTo, string fullSetFolderPath, int coresCount)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            if (kFrom > kTo)
                throw new ArgumentException($"kFrom ({kFrom}) must be <= kTo ({kTo}).");
            if (!isPop && !isIndv)
                throw new ArgumentException("At least one of isPop or isIndv must be true.");

            var harvesterResults = StructureHarvesterInteractionService.GetResultsFolderPath(fullSetFolderPath);
            if (!_directoryService.IsDirectoryExist(harvesterResults) || _directoryService.IsDirectoryEmpty(harvesterResults))
                throw new FileNotFoundException("Structure Harvester results were not found.");

            var fullConfigurationFolderPath = Path.Combine(fullSetFolderPath, CLUMPP_FOLDER_NAME, configurationName);
            if (!_directoryService.IsDirectoryExist(fullConfigurationFolderPath))
                throw new DirectoryNotFoundException($"The directory {fullConfigurationFolderPath} does not exist.");

            var executablePath = Path.Combine(PathConstants.EXTERNAL_PROGRAMS_DEFAULT_FOLDER_PATH, CLUMPP_EXECUTABLE_FILE_NAME);
            if (!File.Exists(executablePath)) throw new FileNotFoundException("CLUMPP executable file not found.", executablePath);

            var fullResultsFolderPath = Path.Combine(fullConfigurationFolderPath, CLUMPP_RESULTS_FOLDER_NAME);

            await ExecuteAsync(async token =>
            {
                Directory.CreateDirectory(fullResultsFolderPath);

                // results of K values outside the new range, and the "highest H/G value" files of the range
                // (they are appended to by the pop and ind runs, so they must start empty)
                var validK = Enumerable.Range(kFrom, kTo - kFrom + 1).ToHashSet();
                foreach (var file in Directory.GetFiles(fullResultsFolderPath))
                {
                    var name = Path.GetFileName(file);
                    var match = KFilePrefixRegex.Match(name);
                    if (!match.Success) continue;

                    int k = int.Parse(match.Groups[1].Value);
                    if (!validK.Contains(k) || name == GetHighestValueFileName(k))
                        File.Delete(file);
                }

                var jobs = BuildJobs(kFrom, kTo, isPop, isIndv, configurationName);
                var hvFileLocks = new ConcurrentDictionary<string, SemaphoreSlim>();

                await RunUnitsAsync(
                    jobs,
                    job => $"K={job.K}",
                    coresCount,
                    (job, context) => RunSingleProcessAsync(job, executablePath, fullConfigurationFolderPath, hvFileLocks, context),
                    token);
            });
        }

        // auxiliary output files with fixed names (CLUMPPConfigurationModel) - parallel runs would overwrite them
        private static readonly string[] AuxiliaryOutputFiles =
        {
            "perm.perm_datafile",
            "everyperm.every_permfile",
            "randomorder.random_inputorderfile"
        };

        private static async Task RunSingleProcessAsync(CLUMPPJob job, string executablePath, string configurationFolder, ConcurrentDictionary<string, SemaphoreSlim> hvFileLocks, UnitContext context)
        {
            var unitTag = $"[K={job.K}]";
            string highestValueLine = string.Empty;
            int totalConfigurations = 0;
            int lastRepeat = 0;
            bool inRunningPhase = false;

            var fullOutFilePath = Path.GetFullPath(Path.Combine(configurationFolder, job.OutFilePath));
            if (File.Exists(fullOutFilePath)) File.Delete(fullOutFilePath);

            // every run works in its own folder, so that the files CLUMPP writes under fixed names don't collide
            var workingDirectory = Path.Combine(configurationFolder, CLUMPP_RESULTS_FOLDER_NAME, $".run_K{job.K}{job.DataType.TrimStart('-')}");
            Directory.CreateDirectory(workingDirectory);
            File.Copy(Path.Combine(configurationFolder, job.ParametersFileName), Path.Combine(workingDirectory, job.ParametersFileName), overwrite: true);

            // CLUMPP rejects file names longer than 100 characters - paths are passed relative to the working folder
            string Relative(string relativeToConfiguration) =>
                Path.GetRelativePath(workingDirectory, Path.GetFullPath(Path.Combine(configurationFolder, relativeToConfiguration)));

            var arguments = $"{job.ParametersFileName} {job.DataType} \"{Relative(job.InputFilePath)}\" -o \"{Relative(job.OutFilePath)}\" -j \"{Relative(job.OutMiscfilePath)}\" -k {job.K}";

            try
            {
                var exitCode = await ExternalProcessRunner.RunAsync(
                    executablePath,
                    arguments,
                    workingDirectory,
                    data =>
                    {
                        if (data.Contains("Press return to exit", StringComparison.OrdinalIgnoreCase)) return;

                        if (data.StartsWith("Error", StringComparison.OrdinalIgnoreCase)) context.Logger.Error($"{unitTag} {data}");
                        else context.Logger.Info($"{unitTag} {data}");

                        if (data.StartsWith("The highest value of H", StringComparison.OrdinalIgnoreCase) ||
                            data.StartsWith("The highest value of G", StringComparison.OrdinalIgnoreCase))
                        {
                            highestValueLine = data;
                        }

                        var line = data.Trim();

                        if (line.StartsWith("In total,") && line.Contains("configurations"))
                        {
                            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 3 && int.TryParse(parts[2], out int parsed))
                                totalConfigurations = parsed;

                            context.ReportProgress(2);
                        }
                        else if (line == "Running...")
                        {
                            inRunningPhase = true;
                        }
                        else if (inRunningPhase && line.StartsWith("Results"))
                        {
                            inRunningPhase = false;
                            context.ReportProgress(95);
                        }
                        else if (inRunningPhase && totalConfigurations > 0)
                        {
                            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length == 2 && int.TryParse(parts[1], out int repeat) && repeat > lastRepeat)
                            {
                                lastRepeat = repeat;
                                context.ReportProgress(2.0 + repeat / (double)totalConfigurations * 88.0);
                            }
                        }
                    },
                    data => context.Logger.Error($"{unitTag} {data}"),
                    context.CancellationToken,
                    closeStandardInput: true);

                if (!File.Exists(fullOutFilePath))
                {
                    context.Logger.Error($"{unitTag} CLUMPP did not produce the output file (exit code {exitCode}).");

                    var dataType = job.IsPop ? "populations" : "individuals";

                    // CLUMPP crashes (access violation) when it finds no valid permutation of the clusters (H = -1)
                    if (exitCode == unchecked((int)0xC0000005) || highestValueLine.TrimEnd().EndsWith(": -1"))
                        throw new InvalidOperationException($"CLUMPP failed to align the runs for K={job.K} ({dataType}): no valid permutation of the clusters was found (H = -1). " +
                                                            "This happens when the replicate runs of this K are not informative (e.g. K is much larger than the structure in the data or the runs are too short).");

                    throw new InvalidOperationException($"CLUMPP did not produce results for K={job.K} ({dataType}).");
                }

                // keep the auxiliary output of the run next to its results, e.g. Results\K2.popq.perm_datafile
                foreach (var fileName in AuxiliaryOutputFiles)
                {
                    var source = Path.Combine(workingDirectory, fileName);
                    if (File.Exists(source))
                        File.Move(source, $"{fullOutFilePath}{Path.GetExtension(fileName)}", overwrite: true);
                }

                if (!string.IsNullOrWhiteSpace(highestValueLine))
                {
                    var hvFilePath = Path.Combine(configurationFolder, CLUMPP_RESULTS_FOLDER_NAME, GetHighestValueFileName(job.K));
                    var lineToWrite = $"{(job.IsPop ? "Pop" : "Ind")}: {highestValueLine}{Environment.NewLine}";

                    // the pop and ind runs of the same K may finish at the same time
                    var fileLock = hvFileLocks.GetOrAdd(hvFilePath, _ => new SemaphoreSlim(1, 1));
                    await fileLock.WaitAsync();
                    try
                    {
                        await File.AppendAllTextAsync(hvFilePath, lineToWrite, Encoding.UTF8);
                    }
                    catch (Exception ex)
                    {
                        context.Logger.Error($"{unitTag} Can't write H/G value: {ex.Message}");
                    }
                    finally { fileLock.Release(); }
                }
            }
            finally
            {
                try { Directory.Delete(workingDirectory, recursive: true); }
                catch (Exception) { /* the process may still hold a file after cancellation */ }
            }
        }

        #endregion

        private string GetExistingCLUMPPFolder(string fullSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);
            if (!_directoryService.IsDirectoryExist(fullSetFolderPath)) throw new DirectoryNotFoundException($"Set folder \"{fullSetFolderPath}\" was not found.");

            var fullCLUMPPFolderPath = Path.Combine(fullSetFolderPath, CLUMPP_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(fullCLUMPPFolderPath)) throw new DirectoryNotFoundException($"CLUMPP folder was not found in set folder: {fullCLUMPPFolderPath}");
            return fullCLUMPPFolderPath;
        }
    }
}
