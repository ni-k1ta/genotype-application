using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Interfaces.MVVM;
using GenotypeApplication.Models.Project;
using GenotypeApplication.MVVM.Infrastructure;
using GenotypeApplication.Services.Project;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace GenotypeApplication.View_models
{
    public class ProjectConfigurationVM : ViewModelErrors, IWindowAware
    {
        private ProjectConfigurationModel _projectModel;

        private readonly IDirectoryService _directoryService;
        private readonly IFileService _fileService;
        private readonly ProjectService _projectService;
        private readonly IDialogService _dialogService;
        private readonly IMessageService _messageService;
        private readonly RecentProjectsService _recentProjectsService;
        private readonly IValidator<string> _nameTextValidator;
        private readonly IValidator<string> _pathTextValidator;
        private readonly IWindowService _windowService;

        private WeakReference<Window>? _currentWindowRef;

        private string _projectName;
        private string _projectPath;
        private bool _projectIsParallelEnabled;
        private int _projectCoresCount;
        private DateTime _projectCreatedAt;
        private DateTime _projectLastModified;

        private bool _isAllCores;
        private bool _isSelectionCores;
        private int _selectedCores;

        private readonly int _maxCores;
        private readonly int _minSelectedCores;
        private readonly int _maxSelectedCores;

        private RecentProjectModel _selectedRecentProject;

        private readonly string PROJECT_DEFAULT_PATH;

        private bool _isNewProject;
        private bool _isSaving;

        public ProjectConfigurationVM(IDirectoryService directoryService, IFileService fileService, IDialogService dialogService, IMessageService messageService, RecentProjectsService recentProjectsService, IValidator<string> nameTextValidator, IValidator<string> pathTextValidator, IWindowService windowService)
        {
            _projectModel = new();

            _directoryService = directoryService;
            _fileService = fileService;
            _projectService = new ProjectService(directoryService, fileService);
            _dialogService = dialogService;
            _messageService = messageService;
            _recentProjectsService = recentProjectsService;
            _nameTextValidator = nameTextValidator;
            _pathTextValidator = pathTextValidator;
            _windowService = windowService;

            _projectName = string.Empty;
            _projectPath = string.Empty;

            RecentProjects = _recentProjectsService.GetRecentProjects();

            ProjectIsParallelEnabled = false;
            IsAllCores = false;
            IsSelectionCores = true;
            SelectedCores = 1;

            _maxCores = AppConstants.MAX_CORES;
            _minSelectedCores = 1;
            _maxSelectedCores = _maxCores - 1;

            _selectedRecentProject = new();

            OpenProjectCommand = new AsyncRelayCommand(execute => OpenProjectAsync());
            SaveChangesCommand = new AsyncRelayCommand(execute => SaveChangesAsync(), canExecute => CanSaveChanges());
            ChangeProjectPathCommand = new RelayCommand(execute => ChangeProjectPath());
            RemoveRecentProjectCommand = new RelayCommand(RemoveRecentProject);
            OpenRecentProjectCommand = new AsyncRelayCommand(OpenRecentProjectAsync);
            DeleteProjectCommand = new RelayCommand(DeleteProject);
            ShowInExplorerCommand = new RelayCommand(ShowProjectInExplorer);
            ResetCommand = new RelayCommand(execute => Reset(), canExecute => CanReset());

            PROJECT_DEFAULT_PATH = PathConstants.PROJECT_DEFAULT_PATH;

            _isNewProject = true;
        }


        public string ProjectName
        {

            get => _projectName;
            set
            {
                if (SetField(ref _projectName, value))
                {
                    ValidateProperty(value, _nameTextValidator.Validate);

                    if (string.IsNullOrWhiteSpace(_projectPath)) ProjectPath = PROJECT_DEFAULT_PATH;
                }
            }
        }
        public string ProjectPath
        {
            get => _projectPath;
            set
            {
                if (SetField(ref _projectPath, value))
                    ValidateProperty(value, _pathTextValidator.Validate);
            }
        }
        public bool ProjectIsParallelEnabled
        {
            get => _projectIsParallelEnabled;
            set
            {
                if (SetField(ref _projectIsParallelEnabled, value))
                {
                    if (value)
                    {
                        IsAllCores = true;
                    }
                    else
                    {
                        IsSelectionCores = true;
                        SelectedCores = 1;
                    }
                }
            }
        }
        public int ProjectCoresCount
        {
            get => _projectCoresCount;
            private set => SetField(ref _projectCoresCount, value);
        }
        public DateTime ProjectCreatedAt
        {
            get => _projectCreatedAt;
            set => SetField(ref _projectCreatedAt, value);
        }
        public DateTime ProjectLastModified
        {
            get => _projectLastModified;
            set => SetField(ref _projectLastModified, value);
        }
        public bool IsAllCores
        {
            get => _isAllCores;
            set
            {
                if (SetField(ref _isAllCores, value))
                    if (value) ProjectCoresCount = _maxCores;
            }
        }
        public bool IsSelectionCores
        {
            get => _isSelectionCores;
            set
            {
                if (SetField(ref _isSelectionCores, value))
                {
                    if (value)
                        if (_projectCoresCount != _selectedCores) ProjectCoresCount = SelectedCores;
                }
            }
        }
        public int SelectedCores
        {
            get => _selectedCores;
            set
            {
                if (SetField(ref _selectedCores, value))
                    ProjectCoresCount = value;
            }
        }
        public int MinSelectedCores => _minSelectedCores;
        public int MaxSelectedCores => _maxSelectedCores;
        public RecentProjectModel SelectedRecentProject
        {
            get => _selectedRecentProject;
            set => SetField(ref _selectedRecentProject, value);
        }

        public ICommand OpenProjectCommand { get; }
        public ICommand SaveChangesCommand { get; }
        public ICommand ResetCommand { get; }
        public ICommand ChangeProjectPathCommand { get; }
        public ICommand RemoveRecentProjectCommand { get; }
        public ICommand OpenRecentProjectCommand { get; }
        public ICommand DeleteProjectCommand { get; }
        public ICommand ShowInExplorerCommand { get; }

        private void Reset()
        {
            _projectModel = new();
            ProjectName = string.Empty;
            ProjectPath = string.Empty;

            ProjectIsParallelEnabled = false;
            IsAllCores = false;
            IsSelectionCores = true;
            SelectedCores = 1;

            ProjectCreatedAt = default;
            ProjectLastModified = default;

            _isNewProject = true;
        }
        private bool CanReset()
        {
            return !_isSaving && (!string.IsNullOrWhiteSpace(_projectName) || (!string.IsNullOrWhiteSpace(_projectPath) && !string.Equals(_projectPath, PROJECT_DEFAULT_PATH)) || _projectIsParallelEnabled || _projectCoresCount != 1);
        }

        private void RemoveRecentProject(object? parameter)
        {
            try
            {
                if (parameter is RecentProjectModel recentProject) _recentProjectsService.RemoveProject(recentProject);

            }
            catch (Exception ex)
            {
                _messageService.ShowError($"An error occurred while trying to remove the recent project: {ex.Message}");
            }
        }
        private async Task OpenRecentProjectAsync(object? parameter)
        {
            if (parameter is RecentProjectModel recentProject && parameter != null)
            {
                string fullProjectFolderPath = Path.Combine(recentProject.Path, recentProject.Name);

                try
                {
                    if (string.IsNullOrWhiteSpace(fullProjectFolderPath)) return;

                    if (!_projectService.IsProjectExist(fullProjectFolderPath))
                    {
                        _messageService.ShowWarning("The selected project was not found. It may have been deleted or modified.");
                        return;
                    }

                    await LoadProjectAsync(fullProjectFolderPath);
                }
                catch (Exception) { }
            }
        }
        private void DeleteProject(object? parameter)
        {
            if (parameter is RecentProjectModel recentProject)
            {
                if (!_messageService.ShowQuetion($"Are you sure you want to delete the project \"{recentProject.Name}\"?")) return;

                string fullProjectFolderPath = Path.Combine(recentProject.Path, recentProject.Name);

                if (!_projectService.IsProjectExist(fullProjectFolderPath)) _messageService.ShowWarning("The selected project was not found. It may have been deleted or modified.");

                try
                {
                    _projectService.Remove(fullProjectFolderPath);
                }
                catch (Exception ex)
                {
                    _messageService.ShowError($"An error occurred while trying to delete the project: {ex.Message}");
                }
                finally { RemoveRecentProject(recentProject); }
            }
        }

        public ObservableCollection<RecentProjectModel> RecentProjects { get; }

        private async Task OpenProjectAsync()
        {
            string fullProjectFolderPath = _dialogService.SelectFolder(PROJECT_DEFAULT_PATH);
            if (string.IsNullOrWhiteSpace(fullProjectFolderPath)) return;

            await LoadProjectAsync(fullProjectFolderPath);
        }
        private async Task LoadProjectAsync(string fullProjectFolderPath)
        {
            try
            {
                _projectModel = await _projectService.LoadAsync(fullProjectFolderPath);
                if (_projectModel == null)
                {
                    _messageService.ShowError("Invalid project configuration data.");
                    return;
                }

                string fullProjectLoadedFolerPath = Path.Combine(_projectModel.Path, _projectModel.Name);

                var projectPath = Directory.GetParent(fullProjectFolderPath)?.FullName;
                if (string.IsNullOrWhiteSpace(projectPath))
                {
                    _messageService.ShowError("Invalid project folder path.");
                    return;
                }

                if (!string.Equals(fullProjectFolderPath, fullProjectLoadedFolerPath)) ProjectPath = projectPath;
                else ProjectPath = _projectModel.Path;

                ProjectName = _projectModel.Name;
                ProjectIsParallelEnabled = _projectModel.IsParallelEnabled;
                ProjectCreatedAt = _projectModel.CreatedAt;
                ProjectLastModified = _projectModel.LastModified;

                if (ProjectIsParallelEnabled)
                {
                    if (_projectModel.CoresCount == _maxCores)
                    {
                        IsAllCores = true;
                    }
                    else
                    {
                        SelectedCores = _projectModel.CoresCount;
                        IsSelectionCores = true;
                    }
                }
                else SelectedCores = 1;

                _isNewProject = false;
            }
            catch (InvalidDataException ide)
            {
                _messageService.ShowError(ide.Message);
                return;
            }
            catch (FileNotFoundException fnfe)
            {
                _messageService.ShowError(fnfe.Message);
                return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                _messageService.ShowError($"Unexpected error when attempting to load the project configuration file: {ex.Message}");
                return;
            }
        }
        private void ShowProjectInExplorer(object? parameter)
        {
            if (parameter is RecentProjectModel project)
            {
                var fullProjectFolderPath = Path.Combine(project.Path, project.Name);

                if (!_projectService.IsProjectExist(fullProjectFolderPath))
                {
                    _messageService.ShowWarning("The selected project was not found. It may have been deleted or modified.");
                    return;
                }

                Process.Start("explorer.exe", $"/select,\"{fullProjectFolderPath}\"");
            }
        }

        private async Task SaveChangesAsync()
        {
            if (!CanSaveChanges()) return;

            var projectName = _projectName;
            var projectPath = _projectPath;
            var isParallelEnabled = _projectIsParallelEnabled;
            var coresCount = _projectCoresCount;

            try
            {
                _isSaving = true;
                bool shouldContinue = true;

                if (_isNewProject)
                {
                    shouldContinue = await CreateProjectAsync(projectName, projectPath, isParallelEnabled, coresCount);
                }
                else
                {
                    shouldContinue = await UpdateProjectAsync(projectName, projectPath, isParallelEnabled, coresCount);
                }

                if (!shouldContinue) return;

                string fullProjectFolderPath = Path.Combine(projectPath, projectName);

                MainWindowVM mainWindowViewModel = new(_projectModel, fullProjectFolderPath, _projectModel.CoresCount, _directoryService, _fileService, _dialogService, _messageService, _pathTextValidator, _nameTextValidator, _windowService);

                if (!_isNewProject)
                {
                    await mainWindowViewModel.LoadProjectSets();
                }

                var mainWindow = _windowService.ShowWindow<MainWindow, MainWindowVM>(mainWindowViewModel);
                mainWindowViewModel.SetCurrentWindow(mainWindow);

                Application.Current.MainWindow = mainWindow;

                _isNewProject = false;

                if (_currentWindowRef != null && _currentWindowRef.TryGetTarget(out var window))
                {
                    window.Hide();

                    mainWindow.Closed += (s, e) =>
                    {
                        AppLifetime.Reset();
                        Application.Current.MainWindow = window;
                        window.Show();
                    };
                }
            }
            catch (Exception ex)
            {
                _messageService.ShowError($"An error occurred while saving the project: {ex.Message}");
            }
            finally { _isSaving = false; }
        }
        private async Task<bool> CreateProjectAsync(string projectName, string projectPath, bool isParallelEnabled, int coresCount)
        {
            string fullProjectFolderPath = Path.Combine(projectPath, projectName);
            if (_projectService.IsProjectExist(fullProjectFolderPath))
            {
                _messageService.ShowWarning("A project with this name already exists.");
                return false;
            }

            var projectModel = ProjectConfigurationModel.Create(projectName, projectPath, isParallelEnabled, coresCount);
            await _projectService.CreateAsync(projectModel);

            _projectModel = projectModel;
            ProjectCreatedAt = _projectModel.CreatedAt;
            ProjectLastModified = _projectModel.LastModified;

            if (ProjectIsParallelEnabled)
            {
                if (_projectModel.CoresCount == _maxCores)
                {
                    IsAllCores = true;
                }
                else
                {
                    SelectedCores = _projectModel.CoresCount;
                    IsSelectionCores = true;
                }
            }
            else SelectedCores = 1;

            _recentProjectsService.AddProject(_projectModel);
            return true;
        }
        private async Task<bool> UpdateProjectAsync(string projectName, string projectPath, bool isParallelEnabled, int coresCount)
        {
            ProjectConfigurationModel oldProjectModel = new(_projectModel);

            if (oldProjectModel.Name != projectName ||
               (_projectService.IsProjectExist(Path.Combine(oldProjectModel.Path, oldProjectModel.Name)) && oldProjectModel.Path != projectPath))
            {
                string fullProjectFolderNewPath = Path.Combine(projectPath, projectName);

                if (_projectService.IsProjectExist(fullProjectFolderNewPath))
                {
                    _messageService.ShowWarning("A project with this name already exists.");
                    return false;
                }
            }

            try
            {
                _projectModel.Update(projectName, projectPath, isParallelEnabled, coresCount);
                _projectService.Actualize(_projectModel, oldProjectModel);

                await _projectService.SaveAsync(_projectModel);

                ProjectLastModified = _projectModel.LastModified;

                _recentProjectsService.UpdateProject(oldProjectModel, _projectModel);
                return true;
            }
            catch (Exception)
            {
                _projectModel = oldProjectModel;
                throw;
            }
        }

        private void ChangeProjectPath()
        {
            string projectFolderPath = _dialogService.SelectFolder(PROJECT_DEFAULT_PATH);
            if (string.IsNullOrWhiteSpace(projectFolderPath)) return;

            ProjectPath = projectFolderPath;
        }

        private bool CanSaveChanges()
        {
            return !_isSaving && !HasErrors && !string.IsNullOrWhiteSpace(_projectName) && !string.IsNullOrWhiteSpace(_projectPath);
        }

        public void SetCurrentWindow(Window window)
        {
            _currentWindowRef = new WeakReference<Window>(window);
        }
    }
}
