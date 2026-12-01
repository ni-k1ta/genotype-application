using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Models.Project;
using System.IO;

namespace GenotypeApplication.Services.Project
{
    public class ProjectService(IDirectoryService directoryService, IFileService fileService)
    {
        private readonly string PROJECT_FILE_EXTENSION = AppConstants.PROJECT_FILE_EXTENSION;

        private readonly IDirectoryService _directoryService = directoryService;
        private readonly IFileService _fileService = fileService;

        public async Task CreateAsync(ProjectConfigurationModel projectModel)
        {
            ArgumentNullException.ThrowIfNull(projectModel);

            string fullProjectPath = Path.Combine(projectModel.Path, projectModel.Name);
            Directory.CreateDirectory(fullProjectPath);

            await SaveAsync(projectModel);
        }

        public async Task<ProjectConfigurationModel> LoadAsync(string fullProjectPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(fullProjectPath)) throw new OperationCanceledException();

                string projectName = Path.GetFileName(fullProjectPath);
                string projectConfigFileName = Path.ChangeExtension(projectName, PROJECT_FILE_EXTENSION);

                string fullProjectConfigFilePath = Path.Combine(fullProjectPath, projectConfigFileName);

                return await _fileService.ReadJsonAsync<ProjectConfigurationModel>(fullProjectConfigFilePath);
            }
            catch (FileNotFoundException fnfe)
            {
                throw new FileNotFoundException("Project configuration file not found.", fnfe.FileName);
            }
            catch (InvalidDataException)
            {
                throw new InvalidDataException("Invalid project configuration data.");
            }
        }

        public async Task SaveAsync(ProjectConfigurationModel projectModel)
        {
            string projectConfigFileName = Path.ChangeExtension(projectModel.Name, PROJECT_FILE_EXTENSION);

            string fullProjectConfigFilePath = Path.Combine(projectModel.Path, projectModel.Name, projectConfigFileName);

            await _fileService.WriteJsonAsync(projectModel, fullProjectConfigFilePath);
        }

        public void Actualize(ProjectConfigurationModel newProjectModel, ProjectConfigurationModel oldProjectModel)
        {
            ArgumentNullException.ThrowIfNull(newProjectModel);
            ArgumentNullException.ThrowIfNull(oldProjectModel);

            if (newProjectModel.Path != oldProjectModel.Path)
            {
                string fullNewProjectPath = Path.Combine(newProjectModel.Path, oldProjectModel.Name);
                string fullOldProjectPath = Path.Combine(oldProjectModel.Path, oldProjectModel.Name);

                if (!IsProjectExist(fullNewProjectPath) && IsProjectExist(fullOldProjectPath))
                    _directoryService.CopyDirectory(fullOldProjectPath, fullNewProjectPath);
            }

            if (newProjectModel.Name != oldProjectModel.Name)
            {
                string fullOldProjectName = Path.Combine(newProjectModel.Path, oldProjectModel.Name);
                string fullNewProjectName = Path.Combine(newProjectModel.Path, newProjectModel.Name);

                Directory.Move(fullOldProjectName, fullNewProjectName);

                string oldProjectConfigFileName = Path.ChangeExtension(oldProjectModel.Name, PROJECT_FILE_EXTENSION);

                string fullOldProjectConfigFilePath = Path.Combine(fullNewProjectName, oldProjectConfigFileName);

                if (File.Exists(fullOldProjectConfigFilePath))
                {
                    string newProjectConfigFileName = Path.ChangeExtension(newProjectModel.Name, PROJECT_FILE_EXTENSION);

                    string fullNewProjectConfigFilePath = Path.Combine(fullNewProjectName, newProjectConfigFileName);

                    File.Move(fullOldProjectConfigFilePath, fullNewProjectConfigFilePath);
                }
            }
        }

        public void Remove(string fullProjectFolderPath)
        {
            if (!IsProjectExist(fullProjectFolderPath)) return;

            _directoryService.DeleteDirectory(fullProjectFolderPath);
        }

        public bool IsProjectExist(string fullProjectFolderPath)
        {
            return _directoryService.IsDirectoryExist(fullProjectFolderPath);
        }
    }
}
