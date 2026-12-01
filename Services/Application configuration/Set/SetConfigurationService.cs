using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Models.Project;
using System.IO;

namespace GenotypeApplication.Services.Set
{
    public class SetConfigurationService
    {
        private const string SET_CONFIGURATION_FILE_EXTENSION = AppConstants.CONFIGURATION_FILES_EXTENSION;
        private const int MAX_SET_NAME_LENGTH = 30;

        private readonly IDirectoryService _directoryService = new DirectoryService();
        private readonly IFileService _fileService = new FileService();

        public void Create(string fullSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSetFolderPath);
            Directory.CreateDirectory(fullSetFolderPath);
        }

        public async Task SaveConfigFileAsync(string fullSetFolderPath, SetModel setModel)
        {
            var fullSetConfigFilePath = Path.Combine(fullSetFolderPath, Path.ChangeExtension(setModel.Name, SET_CONFIGURATION_FILE_EXTENSION));
            await _fileService.WriteJsonAsync(setModel, fullSetConfigFilePath);
        }

        public void Rename(string fullSavedSetFolderPath, string fullNewSetFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSavedSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullNewSetFolderPath);
            Directory.Move(fullSavedSetFolderPath, fullNewSetFolderPath);
        }

        public async Task UpdateConfigFileAsync(string fullSavedSetFolderPath, string fullNewSetFolderPath, SetModel newSetModel)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullSavedSetFolderPath);
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullNewSetFolderPath);
            ArgumentNullException.ThrowIfNull(newSetModel);

            var savedConfigFilePath = Path.Combine(fullNewSetFolderPath, Path.ChangeExtension(Path.GetFileName(fullSavedSetFolderPath), SET_CONFIGURATION_FILE_EXTENSION));
            if (!File.Exists(savedConfigFilePath)) throw new FileNotFoundException($"The configuration file with the set name \"{Path.GetFileName(savedConfigFilePath)}\" was not found.");

            var newConfigFilePath = Path.Combine(fullNewSetFolderPath, Path.ChangeExtension(Path.GetFileName(fullNewSetFolderPath), SET_CONFIGURATION_FILE_EXTENSION));
            if (File.Exists(newConfigFilePath)) throw new IOException("The configuration file with the new set name already exists.");

            File.Move(savedConfigFilePath, newConfigFilePath);

            await SaveConfigFileAsync(fullNewSetFolderPath, newSetModel);
        }

        public async Task<(List<SetModel>, bool allIsOk)> LoadSetsList(string fullProjectFolderPath)
        {
            ArgumentNullException.ThrowIfNullOrWhiteSpace(fullProjectFolderPath);

            if (!_directoryService.IsDirectoryExist(fullProjectFolderPath) || _directoryService.IsDirectoryEmpty(fullProjectFolderPath)) throw new DirectoryNotFoundException();

            bool allConfigsExists = true;
            var sets = new List<SetModel>();

            foreach (var setDirectory in Directory.EnumerateDirectories(fullProjectFolderPath))
            {
                var setConfigurationFilePath = Path.Combine(setDirectory, Path.ChangeExtension(Path.GetFileName(setDirectory), SET_CONFIGURATION_FILE_EXTENSION));

                if (!File.Exists(setConfigurationFilePath))
                {
                    allConfigsExists = false;
                    continue;
                }

                sets.Add(await _fileService.ReadJsonAsync<SetModel>(setConfigurationFilePath));
            }

            return (sets, allConfigsExists);
        }

        public bool IsSetExist(string fullSetFolderPath) => _directoryService.IsDirectoryExist(fullSetFolderPath);

        /// <summary>Returns a free set name derived from <paramref name="baseName"/> (e.g. "Set_2").</summary>
        public string GetUniqueSetName(string fullProjectFolderPath, string baseName)
        {
            for (int i = 2; ; i++)
            {
                var suffix = $"_{i}";
                var prefix = baseName.Length + suffix.Length > MAX_SET_NAME_LENGTH
                    ? baseName[..(MAX_SET_NAME_LENGTH - suffix.Length)]
                    : baseName;
                var candidate = prefix + suffix;

                if (!Directory.Exists(Path.Combine(fullProjectFolderPath, candidate)))
                    return candidate;
            }
        }

        /// <summary>
        /// Creates a new set with the same Structure parameters and data file. Results are copied only up to
        /// <paramref name="copyResultsUpTo"/> (null - no results, i.e. a completely new cycle).
        /// </summary>
        public async Task<SetModel> DuplicateSetAsync(string fullProjectFolderPath, SetModel source, string newName, SetProcessingStage? copyResultsUpTo = null)
        {
            var sourceFolder = Path.Combine(fullProjectFolderPath, source.Name);
            var targetFolder = Path.Combine(fullProjectFolderPath, newName);

            if (!Directory.Exists(sourceFolder)) throw new DirectoryNotFoundException($"Set folder \"{sourceFolder}\" was not found.");
            if (Directory.Exists(targetFolder)) throw new IOException($"Set with name \"{newName}\" already exists.");

            var sourceStructureFolder = Path.Combine(sourceFolder, StructureConstants.STRUCTURE_FOLDER_NAME);
            var targetStructureFolder = Path.Combine(targetFolder, StructureConstants.STRUCTURE_FOLDER_NAME);
            Directory.CreateDirectory(targetStructureFolder);

            try
            {
                // parameters, data file and run settings
                foreach (var file in Directory.GetFiles(sourceStructureFolder))
                    File.Copy(file, Path.Combine(targetStructureFolder, Path.GetFileName(file)));

                bool copyStructure = copyResultsUpTo != null;
                bool copyHarvester = copyResultsUpTo is SetProcessingStage.StructureHarvester;

                if (copyStructure)
                {
                    var results = Path.Combine(sourceStructureFolder, StructureConstants.STRUCTURE_RESULTS_FOLDER_NAME);
                    if (Directory.Exists(results))
                        _directoryService.CopyDirectory(results, Path.Combine(targetStructureFolder, StructureConstants.STRUCTURE_RESULTS_FOLDER_NAME));
                }

                if (copyHarvester)
                {
                    var harvester = Path.Combine(sourceFolder, StructureHarvesterConstants.STRUCTURE_HARVESTER_FOLDER_NAME);
                    if (Directory.Exists(harvester))
                        _directoryService.CopyDirectory(harvester, Path.Combine(targetFolder, StructureHarvesterConstants.STRUCTURE_HARVESTER_FOLDER_NAME));
                }

                var newSet = new SetModel
                {
                    Name = newName,
                    IsStructureProcessed = copyStructure && source.IsStructureProcessed,
                    IsStructureHarvesterProcessed = copyHarvester && source.IsStructureHarvesterProcessed,
                    CreatedAt = DateTime.Now,
                    LastRunAt = copyStructure ? source.LastRunAt : null,
                    Summary = source.Summary,
                    Note = source.Note,
                    CopiedFrom = source.Name
                };

                await SaveConfigFileAsync(targetFolder, newSet);
                return newSet;
            }
            catch
            {
                _directoryService.DeleteDirectory(targetFolder);
                throw;
            }
        }

        /// <summary>
        /// Removes the results of all stages after <paramref name="stage"/> (the CLUMPP and Distruct configurations
        /// are kept) and marks these stages as not processed.
        /// </summary>
        public async Task ResetLaterStagesAsync(string fullProjectFolderPath, SetModel set, SetProcessingStage stage)
        {
            var setFolder = Path.Combine(fullProjectFolderPath, set.Name);

            if (stage < SetProcessingStage.StructureHarvester)
            {
                _directoryService.DeleteDirectory(Path.Combine(setFolder, StructureHarvesterConstants.STRUCTURE_HARVESTER_FOLDER_NAME, StructureHarvesterConstants.STRUCTURE_HARVESTER_RESULTS_FOLDER_NAME));
                set.IsStructureHarvesterProcessed = false;
            }

            if (stage < SetProcessingStage.CLUMPP)
            {
                var clumppFolder = Path.Combine(setFolder, CLUMPPConstants.CLUMPP_FOLDER_NAME);
                if (Directory.Exists(clumppFolder))
                    foreach (var configuration in Directory.EnumerateDirectories(clumppFolder))
                        _directoryService.DeleteDirectory(Path.Combine(configuration, CLUMPPConstants.CLUMPP_RESULTS_FOLDER_NAME));
                set.IsCLUMPPProcessed = false;
            }

            if (stage < SetProcessingStage.Distruct)
            {
                var distructFolder = Path.Combine(setFolder, DistructConstants.DISTRUCT_FOLDER_NAME);
                if (Directory.Exists(distructFolder))
                    foreach (var results in Directory.GetDirectories(distructFolder, DistructConstants.DISTRUCT_RESULTS_FOLDER_NAME, SearchOption.AllDirectories))
                        foreach (var file in Directory.GetFiles(results)) // exported images (subfolder) are kept
                            File.Delete(file);
                set.IsDistructProcessed = false;
            }

            await SaveConfigFileAsync(setFolder, set);
        }
    }
}
