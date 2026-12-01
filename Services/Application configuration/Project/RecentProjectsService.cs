using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Models.Project;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;

namespace GenotypeApplication.Services.Project
{
    public class RecentProjectsService
    {
        private readonly string _filePath;
        private const int MAX_RECENT_PROJECTS = AppConstants.MAX_RECENT_PROJECTS;

        private ObservableCollection<RecentProjectModel> _recentProjects;

        public RecentProjectsService() : this(PathConstants.RECENT_PROJECTS_FILE_DEFAULT_PATH, PathConstants.LEGACY_RECENT_PROJECTS_FILE_PATH) { }

        public RecentProjectsService(string filePath, string? legacyFilePath = null)
        {
            _filePath = filePath;
            MigrateLegacyFile(legacyFilePath);
            _recentProjects = LoadFromFile();
        }

        /// <summary>Versions 1.x stored the list next to the executable - move it to the user data folder.</summary>
        private void MigrateLegacyFile(string? legacyFilePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(legacyFilePath) || File.Exists(_filePath) || !File.Exists(legacyFilePath)) return;

                Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
                File.Copy(legacyFilePath, _filePath);

                try { File.Delete(legacyFilePath); }
                catch (Exception) { /* read-only program folder - the copy is used from now on */ }
            }
            catch (Exception) { /* the list of recent projects is not essential */ }
        }

        public ObservableCollection<RecentProjectModel> GetRecentProjects()
        {
            return _recentProjects;
        }

        public void AddProject(ProjectConfigurationModel projectModel)
        {
            AddOrUpdateProject(projectModel);
        }

        public void UpdateProject(ProjectConfigurationModel oldProjectModel, ProjectConfigurationModel newProjectModel)
        {
            AddOrUpdateProject(newProjectModel, oldProjectModel);
        }

        private void AddOrUpdateProject(ProjectConfigurationModel projectModel, ProjectConfigurationModel? searchModel = null)
        {
            searchModel ??= projectModel;

            var existing = _recentProjects.FirstOrDefault(p =>
                string.Equals(Path.Combine(p.Path, p.Name),
                Path.Combine(searchModel.Path, searchModel.Name),
                StringComparison.OrdinalIgnoreCase));

            if (existing != null)
                _recentProjects.Remove(existing);

            _recentProjects.Insert(0, RecentProjectModel.FromProjectParametersModel(projectModel));

            while (_recentProjects.Count > MAX_RECENT_PROJECTS)
                _recentProjects.RemoveAt(_recentProjects.Count - 1);

            SaveToFile();
        }

        public void RemoveProject(RecentProjectModel recentProject)
        {
            var recentProjectModel = _recentProjects.FirstOrDefault(p =>
                string.Equals(Path.Combine(p.Path, p.Name),
                Path.Combine(recentProject.Path, recentProject.Name),
                StringComparison.OrdinalIgnoreCase));

            if (recentProjectModel != null)
            {
                if (!_recentProjects.Remove(recentProjectModel))
                    return;
                SaveToFile();
            }
        }

        private ObservableCollection<RecentProjectModel> LoadFromFile()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    var json = File.ReadAllText(_filePath);
                    var projects = JsonSerializer.Deserialize<List<RecentProjectModel>>(json);
                    return new ObservableCollection<RecentProjectModel>(projects ?? new List<RecentProjectModel>());
                }

                return new ObservableCollection<RecentProjectModel>();
            }
            catch (Exception)
            {
                return new ObservableCollection<RecentProjectModel>();
            }
        }

        private void SaveToFile()
        {
            try
            {
                var json = JsonSerializer.Serialize(_recentProjects, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                throw new IOException($"Error saving recent projects: {ex.Message}", ex);
            }
        }
    }
}
