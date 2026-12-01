using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Services.Application_configuration.Logger;
using System.IO;

namespace GenotypeApplication.Services.Application_configuration.External_program_interaction
{
    public class StructureHarvesterInteractionService : ExternalProgramServiceBase
    {
        private const string STRUCTURE_HARVESTER_EXECUTABLE_FILE_NAME = StructureHarvesterConstants.STRUCTURE_HARVESTER_EXECUTABLE_FILE_NAME;
        private const string STRUCTURE_HARVESTER_FOLDER_NAME = StructureHarvesterConstants.STRUCTURE_HARVESTER_FOLDER_NAME;
        private const string STRUCTURE_HARVESTER_RESULTS_FOLDER_NAME = StructureHarvesterConstants.STRUCTURE_HARVESTER_RESULTS_FOLDER_NAME;
        public const string EVANNO_FILE_NAME = "evanno.txt";

        public StructureHarvesterInteractionService(IDirectoryService directoryService, IFileService fileService, ProgramLogger logger)
            : base(directoryService, fileService, logger) { }

        public static string GetResultsFolderPath(string fullSetFolderPath) =>
            Path.Combine(fullSetFolderPath, STRUCTURE_HARVESTER_FOLDER_NAME, STRUCTURE_HARVESTER_RESULTS_FOLDER_NAME);

        public static bool HasEvannoResults(string fullSetFolderPath) =>
            File.Exists(Path.Combine(GetResultsFolderPath(fullSetFolderPath), EVANNO_FILE_NAME));

        public void PrepareStructureHarvesterDirectory(string fullCurrentSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullCurrentSetFolderPath);
            Directory.CreateDirectory(Path.Combine(fullCurrentSetFolderPath, STRUCTURE_HARVESTER_FOLDER_NAME));
        }

        public (bool evanno, bool clumpp) LoadConfiguration(string fullSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);

            var resultsFolder = GetResultsFolderPath(fullSetFolderPath);
            if (!_directoryService.IsDirectoryExist(resultsFolder))
                throw new DirectoryNotFoundException($"Structure Harvester result folder for set {Path.GetFileName(fullSetFolderPath)} was not found.");

            return (HasEvannoResults(fullSetFolderPath), HasCLUMPPFiles(resultsFolder));
        }

        private static bool HasCLUMPPFiles(string resultsFolder) =>
            Directory.Exists(resultsFolder) && Directory.EnumerateFiles(resultsFolder).Any(f =>
                f.EndsWith(".indfile", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".popfile", StringComparison.OrdinalIgnoreCase));

        public async Task StartExecution(string fullSetFolderPath, bool evannoParam, bool clumppOutputParam)
        {
            var structureResultsFolder = Path.Combine(fullSetFolderPath, StructureConstants.STRUCTURE_FOLDER_NAME, StructureConstants.STRUCTURE_RESULTS_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(structureResultsFolder) || _directoryService.IsDirectoryEmpty(structureResultsFolder))
                throw new FileNotFoundException("Structure results were not found.");

            var harvesterFolder = Path.Combine(fullSetFolderPath, STRUCTURE_HARVESTER_FOLDER_NAME);
            if (!_directoryService.IsDirectoryExist(harvesterFolder))
                throw new DirectoryNotFoundException($"The directory {harvesterFolder} does not exist.");

            var executablePath = Path.Combine(PathConstants.EXTERNAL_PROGRAMS_DEFAULT_FOLDER_PATH, STRUCTURE_HARVESTER_EXECUTABLE_FILE_NAME);
            if (!File.Exists(executablePath)) throw new FileNotFoundException("Structure Harvester executable file not found.", executablePath);

            var resultsFolder = GetResultsFolderPath(fullSetFolderPath);

            await ExecuteAsync(async token =>
            {
                _directoryService.DeleteDirectory(resultsFolder);
                Directory.CreateDirectory(resultsFolder);

                var arguments = $"--dir=\"{structureResultsFolder}\" --out=\"{resultsFolder}\"" +
                                (evannoParam ? " --evanno" : string.Empty) +
                                (clumppOutputParam ? " --clumpp" : string.Empty);

                var exitCode = await ExternalProcessRunner.RunAsync(
                    executablePath, arguments, null,
                    line => _logger.Info(line),
                    line => _logger.Error(line),
                    token);

                // Structure Harvester may fail (e.g. too few K values for the Evanno method) - check the expected output
                bool evannoMissing = evannoParam && !HasEvannoResults(fullSetFolderPath);
                bool clumppMissing = clumppOutputParam && !HasCLUMPPFiles(resultsFolder);

                if (exitCode != 0 || evannoMissing || clumppMissing)
                {
                    _logger.Error($"Structure Harvester finished with exit code {exitCode}.");
                    throw new InvalidOperationException(
                        evannoMissing ? "Evanno results were not produced. The method requires at least 3 consecutive K values, more than one iteration per K and a non-zero variance of Ln P(Data) - see the Structure Harvester log for the exact reason." :
                        clumppMissing ? "CLUMPP input files were not produced." :
                        $"Structure Harvester exited with code {exitCode}.");
                }
            });
        }

        public void DeleteResults(string fullSetFolderPath) => _directoryService.DeleteDirectory(GetResultsFolderPath(fullSetFolderPath));

        public int GetPopulationsCountFromResults(string fullSetFolderPath)
        {
            var directoryPath = GetResultsFolderPath(fullSetFolderPath);
            if (!Directory.Exists(directoryPath)) return 0;

            string? filePath = Directory.GetFiles(directoryPath, "*.popfile").FirstOrDefault()
                     ?? Directory.GetFiles(directoryPath, "*.indfile").FirstOrDefault();

            if (filePath == null) return 0;

            bool isPopFile = filePath.EndsWith(".popfile", StringComparison.OrdinalIgnoreCase);

            var seenIds = new List<int>();

            foreach (string line in _fileService.ReadFile(filePath))
            {
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                    continue;

                int val;

                if (isPopFile)
                {
                    int colonIndex = trimmed.IndexOf(':');
                    if (colonIndex <= 0 || !int.TryParse(trimmed.AsSpan(0, colonIndex).Trim(), out val))
                        continue;
                }
                else
                {
                    string[] parts = trimmed.Split(':', 2);
                    if (parts.Length < 2) continue;

                    string[] tokens = parts[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length < 4 || !int.TryParse(tokens[3], out val))
                        continue;
                }

                // the file contains one block per run - the first repeated id means the next run started
                if (seenIds.Contains(val))
                    break;

                seenIds.Add(val);
            }

            return seenIds.Count;
        }
    }
}
