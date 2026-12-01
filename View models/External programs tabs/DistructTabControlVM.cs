using GenotypeApplication.Application_windows;
using GenotypeApplication.Constants;
using GenotypeApplication.Interfaces;
using GenotypeApplication.Interfaces.MVVM;
using GenotypeApplication.Models;
using GenotypeApplication.Models.CLUMPP;
using GenotypeApplication.Models.Distruct;
using GenotypeApplication.Models.Project;
using GenotypeApplication.MVVM.Infrastructure;
using GenotypeApplication.Services.Application_configuration.External_program_interaction;
using GenotypeApplication.Services.Application_configuration.Logger;
using GenotypeApplication.Services.Set;
using GenotypeApplication.View_models.External_programs_tabs;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace GenotypeApplication.View_models
{
    public class DistructTabControlVM : ExternalProgramTabVMBase
    {
        #region Status parameters
        private bool _isCreatingNewConfiguration;
        private string _savedConfigurationName;
        private bool _wasSaved;
        #endregion

        #region Configuration parameters
        private string _parametersName;

        private string _infile_label_atop = string.Empty;
        private string _infile_label_below = string.Empty;
        private string _infile_clust_perm = string.Empty;

        private int _kFrom;
        private int _kTo;

        private int _numpops;
        private int _numinds;
        private bool _print_indivs;
        private bool _print_label_atop;
        private bool _print_label_below;
        private bool _print_sep;
        private double _fontheight;
        private double _dist_above;
        private double _dist_below;
        private double _boxheight;
        private double _indivwidth;

        private readonly Dictionary<int, string> _orientationOptions = new()
        {
            { 0, "Horizontal" },
            { 1, "Vertical" },
            { 2, "Reverse horizontal" },
            { 3, "Reverse vertical" }
        };
        private int _selectedOrientation = 0;

        private double _xorigin;
        private double _yorigin;
        private double _xscale;
        private double _yscale;
        private double _angle_label_atop;
        private double _angle_label_below;
        private double _linewidth_rim;
        private double _linewidth_sep;
        private double _linewidth_ind;
        private bool _grayscale;
        private bool _echo_data;
        private bool _reprint_data;
        private bool _print_infile_name;
        private bool _print_color_brewer;
        #endregion

        #region Additional parameters
        private bool _isPDF;
        private bool _isPNG;
        private bool _isJPEG;
        private bool _isBMP;
        private string _selectedKForExport = ALL_K_EXPORT_OPTION;
        private List<string> _kForExportItems = new();
        private bool _isExporting;

        private int _selectedKForPreview;
        private List<int> _kForPreviewItems = new();
        private bool _isPreviewing;
        #endregion

        #region Services parameters
        private ParametersChangesTracker<DistructConfigurationModel> _changesTracker = new();
        private DistructInteractionService _distructInteractionService;
        private readonly IWindowService _windowService;
        #endregion

        public DistructTabControlVM(WorkflowStateModel workflowState, int coresCount, string fullProjectFolderPath, SetConfigurationService setConfigurationService, IDialogService dialogService, IDirectoryService directoryService, IFileService fileService, IMessageService messageService, IValidator<string> pathValidator, IValidator<string> parameterNameValidator, LoggerService loggerService, IValidator<(int kStart, int kEnd, int startLimited, int endLimited)> kRangeValidator, IWindowService windowService) : base(workflowState, SetProcessingStage.Distruct, coresCount, fullProjectFolderPath, setConfigurationService, directoryService, fileService, messageService, dialogService, loggerService, pathValidator, parameterNameValidator, kRangeValidator)
        {
            _parametersName = string.Empty;
            _savedConfigurationName = string.Empty;

            _kFrom = 2;
            _kTo = 3;

            RebuildConfigurationParametersItems();
            SelectedConfigurationParameters = ConfigurationParametersItems.LastOrDefault();

            PropertyChanged += OnLimitedValuesChanged;

            SaveChangesAsyncCommand = new AsyncRelayCommand(execute => SaveChangesAsync(), canExecute => CanSaveChanges());
            StartDistructAsyncCommand = new AsyncRelayCommand(execute => StartDistructAsync(), canExecute => CanStartDistruct());
            StopDistructCommand = new RelayCommand(execute => StopDistruct(), canExecute => CanStopDistruct());
            SelectLabelsAtopFileCommand = new RelayCommand(execute => SelectLabelsAtopFile());
            SelectLabelsBelowFileCommand = new RelayCommand(execute => SelectLabelsBelowFile());
            ConfigureColorPaletteCommand = new RelayCommand(execute => ConfigureColorPalette());
            ExportCommand = new AsyncRelayCommand(execute => Export(), canExecute => CanExport());
            GeneratePreviewCommand = new AsyncRelayCommand(execute => GeneratePreview(), canExecute => CanGeneratePreview());
            DetermineOptimalValuesCommand = new RelayCommand(execute => DetermineOptimalValues());
            SelectClustPermFileCommand = new RelayCommand(execute => SelectClustPermFile());

            _windowService = windowService;

            _distructInteractionService = new DistructInteractionService(directoryService, fileService, _logger);

            _distructInteractionService.ProgressChanged += value =>
            {
                if (_distructCompleted || DistructStopped) return;
                if (value >= 100) return;

                UIDispatcherHelper.RunOnUI(() =>
                {
                    if (_distructCompleted || DistructStopped) return;
                    DistructProgress = value;
                    DistructProgressText = $"[{CurrentSet?.Name}|{_savedConfigurationName}] In progress... {value:F0}%";
                });
            };

            ToggleExpandCommand = new RelayCommand(_ => IsExpanded = !IsExpanded);
            SelectExportFolderCommand = new RelayCommand(_ => SelectExportFolder());
            ResetExportFolderCommand = new RelayCommand(_ => ExportFolderPath = string.Empty);
        }

        protected override void ResetProgress()
        {
            UIDispatcherHelper.RunOnUI(() =>
            {
                DistructProgress = 0;
                DistructProgressText = "Not started";
            });
            DistructStopped = false;
            DistructCompleted = false;
        }

        private void OnLimitedValuesChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender == null) return;

            if (e.PropertyName == nameof(PredefinedCLUMPPKStart))
                KFrom = PredefinedCLUMPPKStart;

            if (e.PropertyName == nameof(PredefinedCLUMPPKEnd))
                KTo = PredefinedCLUMPPKEnd;

            if (e.PropertyName == nameof(PredefinedIndvCount))
                NUMINDS = PredefinedIndvCount;

            if (e.PropertyName == nameof(PredefinedPopCount))
                NUMPOPS = PredefinedPopCount;

            if (e.PropertyName == nameof(CurrentCLUMPPConfigurationModel))
            {
                OnPropertyChanged(nameof(IsIndividualsLabelsEnabled));

                if (CurrentCLUMPPConfigurationModel == null)
                {
                    _savedConfigurationParametersItems.Clear();
                    RebuildConfigurationParametersItems();
                    SelectedConfigurationParameters = ConfigurationParametersItems.LastOrDefault();
                    ConfigurationName = string.Empty;
                    return;
                }

                if (!CurrentCLUMPPConfigurationModel.HasIndvResults) { PRINT_INDIVS = false; }
            }
        }
        private void ValidateKRange()
        {
            // Distruct works on CLUMPP results, so K must lie within the CLUMPP range (when it is known)
            bool clumppRangeKnown = PredefinedCLUMPPKEnd > 0;

            // no set selected yet - the allowed range is unknown, nothing to highlight
            if (!clumppRangeKnown && PredefinedStructureKEnd == 0)
            {
                ClearErrors(nameof(KFrom));
                ClearErrors(nameof(KTo));
                return;
            }
            var args = clumppRangeKnown
                ? (KFrom, KTo, int.Max(2, PredefinedCLUMPPKStart), PredefinedCLUMPPKEnd)
                : (KFrom, KTo, int.Max(2, PredefinedStructureKStart), PredefinedStructureKEnd);
            ValidateProperty(args, _kRangeValidator.Validate, nameof(KFrom));
            ValidateProperty(args, _kRangeValidator.Validate, nameof(KTo));
        }

        #region Configuration parameters properties
        public string ConfigurationName
        {
            get => _parametersName;
            set
            {
                if (SetField(ref _parametersName, value))
                    ValidateName(value);
            }
        }
        public string INFILE_LABEL_ATOP //
        {
            get => _infile_label_atop;
            set
            {
                if (SetField(ref _infile_label_atop, value))
                    _pathValidator.Validate(value);
            }
        }
        public string INFILE_LABEL_BELOW //
        {
            get => _infile_label_below;
            set
            {
                if (SetField(ref _infile_label_below, value))
                    _pathValidator.Validate(value);
            }
        }
        public string INFILE_CLUST_PERM //
        {
            get => _infile_clust_perm;
            set { SetField(ref _infile_clust_perm, value ?? string.Empty); }
        }

        // cluster colors are stored with the configuration (colors.json); the saved state is used for runs
        private DistructColorSettings _colorSettings = new();
        private DistructColorSettings _savedColorSettings = new();
        private string _savedClustPermFilePath = string.Empty;

        private bool AreColorsChanged =>
            !_colorSettings.IsSameAs(_savedColorSettings) ||
            !string.Equals(INFILE_CLUST_PERM, _savedClustPermFilePath, StringComparison.OrdinalIgnoreCase);

        private static List<ClusterColorItem> GetColors(DistructColorSettings settings, bool colorBrewer) =>
            colorBrewer ? settings.ColorBrewerColors : settings.CustomColors;

        public int KFrom
        {
            get => _kFrom;
            set
            {
                if (SetField(ref _kFrom, value))
                {
                    ValidateKRange();
                    if (!HasErrorsFor(nameof(KFrom)) && !HasErrorsFor(nameof(KTo)))
                        RebuildKForPreviewItems();
                }
            }
        }
        public int KTo
        {
            get => _kTo;
            set
            {
                if (SetField(ref _kTo, value))
                {
                    ValidateKRange();
                    if (value < 3 || value > 12)
                        PRINT_COLOR_BREWER = false;
                    OnPropertyChanged(nameof(IsColorBrewerEnabled));
                }
            }
        }

        public int NUMPOPS//
        {
            get => _numpops;
            set { SetField(ref _numpops, value); }
        }
        public int NUMINDS//
        {
            get => _numinds;
            set { SetField(ref _numinds, value); }
        }
        public bool PRINT_INDIVS//
        {
            get => _print_indivs;
            set { SetField(ref _print_indivs, value); }
        }
        public bool PRINT_LABEL_ATOP //
        {
            get => _print_label_atop;
            set { SetField(ref _print_label_atop, value); }
        }
        public bool PRINT_LABEL_BELOW //
        {
            get => _print_label_below;
            set { SetField(ref _print_label_below, value); }
        }
        public bool PRINT_SEP //
        {
            get => _print_sep;
            set { SetField(ref _print_sep, value); }
        }
        public double FONTHEIGHT //
        {
            get => _fontheight;
            set { SetField(ref _fontheight, value); }
        }
        public double DIST_ABOVE //
        {
            get => _dist_above;
            set { SetField(ref _dist_above, value); }
        }
        public double DIST_BELOW//
        {
            get => _dist_below;
            set { SetField(ref _dist_below, value); }
        }
        public double BOXHEIGHT //
        {
            get => _boxheight;
            set { SetField(ref _boxheight, value); }
        }
        public double INDIVWIDTH //
        {
            get => _indivwidth;
            set { SetField(ref _indivwidth, value); }
        }

        public Dictionary<int, string> OrientationOptions => _orientationOptions;//
        public int SelectedOrientation//
        {
            get => _selectedOrientation;
            set
            {
                if (SetField(ref _selectedOrientation, value))
                {
                    OnPropertyChanged(nameof(PrintInfileNameEnabled));

                    if (value != 0) PRINT_INFILE_NAME = false;
                }
            }
        }

        public double XORIGIN //
        {
            get => _xorigin;
            set { SetField(ref _xorigin, value); }
        }
        public double YORIGIN //
        {
            get => _yorigin;
            set { SetField(ref _yorigin, value); }
        }
        public double XSCALE //
        {
            get => _xscale;
            set { SetField(ref _xscale, value); }
        }
        public double YSCALE//
        {
            get => _yscale;
            set { SetField(ref _yscale, value); }
        }
        public double ANGLE_LABEL_ATOP//
        {
            get => _angle_label_atop;
            set { SetField(ref _angle_label_atop, value); }
        }
        public double ANGLE_LABEL_BELOW//
        {
            get => _angle_label_below;
            set { SetField(ref _angle_label_below, value); }
        }
        public double LINEWIDTH_RIM//
        {
            get => _linewidth_rim;
            set { SetField(ref _linewidth_rim, value); }
        }
        public double LINEWIDTH_SEP//
        {
            get => _linewidth_sep;
            set { SetField(ref _linewidth_sep, value); }
        }
        public double LINEWIDTH_IND //
        {
            get => _linewidth_ind;
            set { SetField(ref _linewidth_ind, value); }
        }
        public bool GRAYSCALE //
        {
            get => _grayscale;
            set
            {
                if (SetField(ref _grayscale, value))
                {
                    if (value) PRINT_COLOR_BREWER = false;
                }
            }
        }
        public bool ECHO_DATA//
        {
            get => _echo_data;
            set { SetField(ref _echo_data, value); }
        }
        public bool REPRINT_DATA //
        {
            get => _reprint_data;
            set { SetField(ref _reprint_data, value); }
        }
        public bool PRINT_INFILE_NAME //
        {
            get => _print_infile_name;
            set { SetField(ref _print_infile_name, value); }
        }
        public bool PRINT_COLOR_BREWER//
        {
            get => _print_color_brewer;
            set
            {
                if (SetField(ref _print_color_brewer, value))
                {
                    if (value) GRAYSCALE = false;
                }
            }
        }

        public bool IsColorBrewerEnabled => KTo >= 3 && KTo <= 12;
        public bool IsIndividualsLabelsEnabled => CurrentCLUMPPConfigurationModel?.HasIndvResults ?? false;
        #endregion

        #region Commands properties
        public ICommand SaveChangesAsyncCommand { get; }
        public AsyncRelayCommand StartDistructAsyncCommand { get; }
        public RelayCommand StopDistructCommand { get; }
        public ICommand SelectLabelsAtopFileCommand { get; }
        public ICommand SelectLabelsBelowFileCommand { get; }
        public ICommand ConfigureColorPaletteCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand GeneratePreviewCommand { get; }
        public ICommand DetermineOptimalValuesCommand { get; }
        public ICommand SelectClustPermFileCommand { get; }

        #endregion

        #region Enable properties
        public bool PrintInfileNameEnabled => SelectedOrientation == 0;
        #endregion

        private void DetermineOptimalValues()
        {
            double plotWidth = NUMINDS * INDIVWIDTH;
            double margin = 28;

            switch (SelectedOrientation)
            {
                case 0: // rotate 0 — вправо и вверх
                    XORIGIN = margin;
                    YORIGIN = margin;
                    break;

                case 1: // rotate 90 — вверх и влево
                    XORIGIN = BOXHEIGHT + margin;
                    YORIGIN = margin;
                    break;

                case 2: // rotate 180 — влево и вниз
                    XORIGIN = plotWidth + margin;
                    YORIGIN = BOXHEIGHT + margin;
                    break;

                case 3: // rotate 270 — вниз и вправо
                    XORIGIN = margin;
                    YORIGIN = plotWidth + margin;
                    break;
            }
        }

        #region Additional parameters properties
        public bool IsPDF
        {
            get => _isPDF;
            set { SetField(ref _isPDF, value); }
        }
        public bool IsPNG
        {
            get => _isPNG;
            set { SetField(ref _isPNG, value); }
        }
        public bool IsJPEG
        {
            get => _isJPEG;
            set { SetField(ref _isJPEG, value); }
        }
        public bool IsBMP
        {
            get => _isBMP;
            set { SetField(ref _isBMP, value); }
        }
        public const string ALL_K_EXPORT_OPTION = "All K";

        /// <summary>"All K" or a single K value.</summary>
        public string SelectedKForExport
        {
            get => _selectedKForExport;
            set { SetField(ref _selectedKForExport, value); }
        }
        public List<string> KForExportItems
        {
            get => _kForExportItems;
            set { SetField(ref _kForExportItems, value); }
        }

        private string _exportFolderPath = string.Empty;
        /// <summary>Folder for exported images; empty - the "Exported" folder of the configuration results.</summary>
        public string ExportFolderPath
        {
            get => _exportFolderPath;
            set { SetField(ref _exportFolderPath, value ?? string.Empty); }
        }
        public ICommand SelectExportFolderCommand { get; }
        public ICommand ResetExportFolderCommand { get; }

        private void SelectExportFolder()
        {
            var folder = _dialogService.SelectFolder(string.IsNullOrWhiteSpace(ExportFolderPath) ? PathConstants.DEFAULT_DOCUMENTS_PATH : ExportFolderPath);
            if (!string.IsNullOrWhiteSpace(folder)) ExportFolderPath = folder;
        }

        public int SelectedKForPreview
        {
            get => _selectedKForPreview;
            set { SetField(ref _selectedKForPreview, value); }
        }
        public List<int> KForPreviewItems
        {
            get => _kForPreviewItems;
            set { SetField(ref _kForPreviewItems, value); }
        }
        #endregion

        #region Rebuilders methods
        private void ResetParameters()
        {
            var newConfiguration = new DistructConfigurationModel();

            ConfigurationName = string.Empty;
            SetConfigurationParameters(newConfiguration);
            ResetColors();

            NUMINDS = PredefinedIndvCount;
            NUMPOPS = PredefinedPopCount;

            KFrom = PredefinedCLUMPPKStart;
            KTo = PredefinedCLUMPPKEnd;
        }
        private void RebuildConfigurationParametersItems()
        {
            UIDispatcherHelper.RunOnUI(() =>
            {
                ConfigurationParametersItems.Clear();

                foreach (DistructConfigurationModel item in _savedConfigurationParametersItems)
                    ConfigurationParametersItems.Add(item);

                ConfigurationParametersItems.Add(CreateNewSetPlaceholder);
            });
        }
        private void RebuildKForExportItems(int kFrom, int kTo)
        {
            var items = new List<string> { ALL_K_EXPORT_OPTION };
            for (int i = kFrom; i <= kTo; i++)
                items.Add(i.ToString());

            UIDispatcherHelper.RunOnUI(() =>
            {
                KForExportItems = items;
                if (!KForExportItems.Contains(SelectedKForExport))
                    SelectedKForExport = KForExportItems.First();
            });
        }
        private void RebuildKForPreviewItems()
        {
            List<int> items = new();
            for (int i = KFrom; i <= KTo; i++)
                items.Add(i);
            UIDispatcherHelper.RunOnUI(() =>
            {
                KForPreviewItems = items;
                if (!KForPreviewItems.Contains(SelectedKForPreview))
                    SelectedKForPreview = KForPreviewItems.FirstOrDefault();
            });
        }
        #endregion

        #region Preview region

        private ObservableCollection<PreviewItem> _previewImages = new();
        public ObservableCollection<PreviewItem> PreviewImages
        {
            get => _previewImages;
            set { SetField(ref _previewImages, value); }
        }

        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set { SetField(ref _isExpanded, value); }
        }

        private async Task GeneratePreview()
        {
            if (CurrentSet == null || CurrentCLUMPPConfigurationModel == null) return;

            var configurationName = _savedConfigurationName;
            var clumppConfigurationName = CurrentCLUMPPConfigurationModel.ParametersName;
            var currentSetName = CurrentSet.Name;
            var fullCurrentSetFolderPath = Path.Combine(_fullProjectFolderPath, currentSetName);

            int kFrom = KFrom;
            int kTo = KTo;

            if (kFrom > kTo)
            {
                _messageService.ShowError($"KFrom ({kFrom}) must be <= KTo ({kTo}).");
                return;
            }

            try
            {
                _isPreviewing = true;
                PreviewImages.Clear();
                PreviewImages = [];

                var progress = new Progress<PreviewItem>(item =>
                {
                    PreviewImages.Add(item);
                });

                var clusterColorItems = GetColors(_colorSettings, PRINT_COLOR_BREWER);

                await _distructInteractionService.GeneratePreviewsForRangeAsync(
                    fullCurrentSetFolderPath,
                    clumppConfigurationName,
                    configurationName,
                    kFrom,
                    kTo,
                    INFILE_CLUST_PERM,
                    clusterColorItems,
                    GRAYSCALE,
                    progress,
                    AppLifetime.GlobalCts.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!PRINT_COLOR_BREWER)
                    _messageService.ShowError($"An error occurred while generating the preview images: {ex.Message} It is possible that the cluster color configuration file uses ColorBrewer values, but ColorBrewer is not enabled in the settings.");
                else
                    _messageService.ShowError($"An error occurred while generating the preview images: {ex.Message}");
            }
            finally
            {
                _isPreviewing = false;
            }
        }

        private bool CanGeneratePreview()
        {
            return CurrentSet != null &&
                   CurrentCLUMPPConfigurationModel != null &&
                   SelectedConfigurationParameters != null &&
                   !HasErrors &&
                   _wasSaved &&
                   !_isPreviewing &&
                   PRINT_COLOR_BREWER == _changesTracker.GetSnapshot()?.PRINT_COLOR_BREWER;
        }

        public ICommand ToggleExpandCommand { get; }
        #endregion

        #region Export region
        private async Task Export()
        {
            if (CurrentSet == null || CurrentCLUMPPConfigurationModel == null) return;

            var configurationName = _savedConfigurationName;
            var clumppConfigurationName = CurrentCLUMPPConfigurationModel.ParametersName;

            var currentSetName = CurrentSet.Name;
            var fullCurrentSetFolderPath = Path.Combine(_fullProjectFolderPath, currentSetName);

            var (format, ks) = GetExportOptions();
            if (format == DistructConstants.OutputFormat.None || ks.Count == 0) return;

            var kDescription = ks.Count == 1 ? $"K={ks[0]}" : $"K={ks.First()}-{ks.Last()}";

            try
            {
                _isExporting = true;
                var outputFolder = await _distructInteractionService.ExportResultsAsync(fullCurrentSetFolderPath, clumppConfigurationName, configurationName, format, ks, ExportFolderPath);

                _messageService.ShowInformation($"Results for {kDescription} were successfully exported in selected format(s) to \"{outputFolder}\".");
                Process.Start("explorer.exe", $"\"{outputFolder}\"");
            }
            catch (Exception ex)
            {
                _messageService.ShowError($"An error occurred while exporting results for {kDescription}: {ex.Message}");
            }
            finally
            {
                _isExporting = false;
            }
        }
        private bool CanExport()
        {
            return CurrentSet != null &&
                   CurrentCLUMPPConfigurationModel != null &&
                   SelectedConfigurationParameters != null &&
                   _distructCompleted &&
                   (IsPDF || IsPNG || IsJPEG || IsBMP) &&
                   !_isExporting;
        }
        private (DistructConstants.OutputFormat format, List<int> ks) GetExportOptions()
        {
            DistructConstants.OutputFormat format = DistructConstants.OutputFormat.None;
            if (IsPDF) format |= DistructConstants.OutputFormat.Pdf;
            if (IsPNG) format |= DistructConstants.OutputFormat.Png;
            if (IsJPEG) format |= DistructConstants.OutputFormat.Jpeg;
            if (IsBMP) format |= DistructConstants.OutputFormat.Bmp;

            var ks = SelectedKForExport == ALL_K_EXPORT_OPTION
                ? KForExportItems.Where(i => i != ALL_K_EXPORT_OPTION).Select(int.Parse).ToList()
                : int.TryParse(SelectedKForExport, out var k) ? new List<int> { k } : new List<int>();

            return (format, ks);
        }
        #endregion

        private void SelectLabelsAtopFile()
        {
            INFILE_LABEL_ATOP = _dialogService.SelectFile(PathConstants.DEFAULT_DOCUMENTS_PATH);
        }
        private void SelectLabelsBelowFile()
        {
            INFILE_LABEL_BELOW = _dialogService.SelectFile(PathConstants.DEFAULT_DOCUMENTS_PATH);
        }
        private void SelectClustPermFile()
        {
            INFILE_CLUST_PERM = _dialogService.SelectFile(PathConstants.DEFAULT_DOCUMENTS_PATH);
        }

        private void ConfigureColorPalette()
        {
            // the dialogs start from the colors configured so far
            var updated = _colorSettings.Clone();

            if (PRINT_COLOR_BREWER)
            {
                ColorBrewerConfigurationVM colorBrewerConfigurationVM = new(KTo, _windowService, updated.ColorBrewerFamily);

                if (_windowService.ShowDialogWindow<ColorBrewerConfigurationWindow, ColorBrewerConfigurationVM>(colorBrewerConfigurationVM) != true) return;

                updated.ColorBrewerFamily = colorBrewerConfigurationVM.SelectedScheme?.Family;
                updated.ColorBrewerColors = colorBrewerConfigurationVM.Items.ToList();
            }
            else
            {
                DistructColorsConfigurationVM distructColorsConfigurationVM = new(KTo, GRAYSCALE, _windowService, updated.CustomColors);

                if (_windowService.ShowDialogWindow<DistructColorsConfigurationWindow, DistructColorsConfigurationVM>(distructColorsConfigurationVM) != true) return;

                updated.CustomColors = distructColorsConfigurationVM.Items.ToList();
            }

            _colorSettings = updated;
            CommandManager.InvalidateRequerySuggested();
        }

        #region ComboBox of configuration parameters
        private DistructConfigurationModel? _selectedConfigurationParameters = new();
        private ObservableCollection<DistructConfigurationModel> _savedConfigurationParametersItems = new();

        public DistructConfigurationModel? SelectedConfigurationParameters
        {
            get => _selectedConfigurationParameters;
            set
            {
                if (IsRunning)
                {
                    return;
                }
                if (SetField(ref _selectedConfigurationParameters, value))
                {
                    if (value == CreateNewSetPlaceholder)
                    {
                        if (!_isCreatingNewConfiguration) ResetParameters();

                        _isCreatingNewConfiguration = true;
                        _wasSaved = false;
                        ConfigurationName = string.Empty;
                        ResetProgress(); // the progress of the previously selected configuration is not relevant

                        _selectedConfigurationParameters = null;
                    }
                    else if (value != null)
                    {
                        if (!IsValidDistructConfiguration(value))
                        {
                            _messageService.ShowWarning($"Distruct configuration folder with name \"{value.ParametersName}\" was not found.");

                            _savedConfigurationParametersItems.Remove(value);
                            RebuildConfigurationParametersItems();
                            return;
                        }

                        _ = LoadSelectedDistructConfigurationAsync(value);
                    }
                }
            }
        }
        private bool IsValidDistructConfiguration(DistructConfigurationModel configuration)
        {
            if (CurrentSet == null || CurrentCLUMPPConfigurationModel == null) return false;
            var setName = CurrentSet.Name;
            var fullSetFolderPath = Path.Combine(_fullProjectFolderPath, setName);
            return _distructInteractionService.IsConfigurationExist(fullSetFolderPath, CurrentCLUMPPConfigurationModel.ParametersName, configuration.ParametersName) && !_directoryService.IsDirectoryEmpty(Path.Combine(fullSetFolderPath, DistructConstants.DISTRUCT_FOLDER_NAME, CurrentCLUMPPConfigurationModel.ParametersName, configuration.ParametersName));
        }
        public ObservableCollection<DistructConfigurationModel> ConfigurationParametersItems { get; } = new();
        public static readonly DistructConfigurationModel CreateNewSetPlaceholder = new() { ParametersName = "Create new" };
        #endregion

        #region Progress parameters
        private double _distructProgress;
        public double DistructProgress
        {
            get => _distructProgress;
            set { SetField(ref _distructProgress, value); }
        }

        private string _distructProgressText = "Not started";
        public string DistructProgressText
        {
            get => _distructProgressText;
            set { SetField(ref _distructProgressText, value); }
        }

        private bool _distructStopped;
        public bool DistructStopped
        {
            get => _distructStopped;
            set { SetField(ref _distructStopped, value); }
        }
        private bool _distructCompleted;
        public bool DistructCompleted
        {
            get => _distructCompleted;
            set { SetField(ref _distructCompleted, value); }
        }
        #endregion

        #region Load parameters methods
        protected override async Task LoadSelectedSetParametersAsync(SetModel? set)
        {
            if (set == null ||
                !_directoryService.IsDirectoryExist(Path.Combine(_fullProjectFolderPath, set.Name, DistructConstants.DISTRUCT_FOLDER_NAME)) ||
                _directoryService.IsDirectoryEmpty(Path.Combine(_fullProjectFolderPath, set.Name, DistructConstants.DISTRUCT_FOLDER_NAME)))
            {
                ResetProgress();
            }
            else
            {
                UIDispatcherHelper.RunOnUI(() =>
                {
                    DistructProgress = 0;
                    DistructProgressText = "Choose configuration...";
                });
                DistructStopped = false;
                DistructCompleted = false;
            }
        }
        protected override async Task LoadSelectedCLUMPPConfigurationAsync(CLUMPPConfigurationModel? configuration)
        {
            if (configuration == null ||
                CurrentSet == null ||
                !_directoryService.IsDirectoryExist(Path.Combine(_fullProjectFolderPath, CurrentSet.Name, DistructConstants.DISTRUCT_FOLDER_NAME, configuration.ParametersName)) ||
                _directoryService.IsDirectoryEmpty(Path.Combine(_fullProjectFolderPath, CurrentSet.Name, DistructConstants.DISTRUCT_FOLDER_NAME, configuration.ParametersName)) ||
                !configuration.IsProcessed ||
                !configuration.HasPopResults)
            {
                _savedConfigurationParametersItems.Clear();
                RebuildConfigurationParametersItems();
                SelectedConfigurationParameters = ConfigurationParametersItems.LastOrDefault();
                ConfigurationName = string.Empty;
                return;
            }

            var setName = CurrentSet.Name;
            var fullSetFolderPath = Path.Combine(_fullProjectFolderPath, setName);
            ConfigurationName = string.Empty;

            try
            {
                var configurations = await _distructInteractionService.LoadConfigurationsListAsync(fullSetFolderPath, configuration.ParametersName);

                _savedConfigurationParametersItems.Clear();

                foreach (var config in configurations)
                    _savedConfigurationParametersItems.Add(config);

                RebuildConfigurationParametersItems();

                UIDispatcherHelper.RunOnUI(() =>
                {
                    DistructProgress = 0;
                    DistructProgressText = "Choose configuration...";
                });
                DistructStopped = false;
                DistructCompleted = false;
            }
            catch (Exception ex)
            {
                _messageService.ShowError($"An error occurred while loading Distruct configurations: {ex.Message}");
            }
        }
        private async Task LoadSelectedDistructConfigurationAsync(DistructConfigurationModel? configuration)
        {
            if (configuration == null || CurrentSet == null || CurrentCLUMPPConfigurationModel == null) return;

            var setName = CurrentSet.Name;
            var fullSetFolderPath = Path.Combine(_fullProjectFolderPath, setName);

            try
            {
                var (configurationModel, kFrom, kTo) = await _distructInteractionService.LoadConfigurationAsync(fullSetFolderPath, CurrentCLUMPPConfigurationModel.ParametersName, configuration.ParametersName);

                SetConfigurationParameters(configurationModel);
                _savedConfigurationName = configurationModel.ParametersName;

                _isCreatingNewConfiguration = false;
                _wasSaved = true;

                _changesTracker.TakeModelSnapshot(configurationModel);
                ApplySavedColors(fullSetFolderPath, CurrentCLUMPPConfigurationModel.ParametersName, configurationModel.ParametersName);

                if (kFrom == 0 || kTo == 0)
                {
                    KFrom = 2;
                    KTo = 3;

                    UIDispatcherHelper.RunOnUI(() =>
                    {
                        DistructProgressText = $"[{CurrentSet?.Name}|{_savedConfigurationName}] Not started";
                        DistructProgress = 0;
                    });
                    DistructStopped = false;
                    _distructCompleted = false;
                    return;
                }

                KFrom = kFrom;
                KTo = kTo;
                UIDispatcherHelper.RunOnUI(() =>
                {
                    DistructProgress = 100;
                    DistructProgressText = $"[{CurrentSet?.Name}|{_savedConfigurationName}] Completed";
                });
                DistructStopped = false;
                _distructCompleted = true;
                RebuildKForExportItems(KFrom, KTo);
            }
            catch (Exception ex)
            {
                _messageService.ShowError($"An error occurred while loading Distruct configuration with name \"{configuration.ParametersName}\": {ex.Message}");
            }
        }
        #endregion

        #region Save parameters methods
        private async Task SaveChangesAsync()
        {
            var configuration = GetConfigurationParameters();

            if (CurrentSet == null ||
                CurrentCLUMPPConfigurationModel == null ||
                HasErrors ||
                string.IsNullOrEmpty(configuration.ParametersName))
                return;

            var currentSetName = CurrentSet.Name;
            var fullCurrentSetFolderPath = Path.Combine(_fullProjectFolderPath, currentSetName);

            var clumppConfigurationName = CurrentCLUMPPConfigurationModel.ParametersName;

            bool isNameChanged = !_isCreatingNewConfiguration && _savedConfigurationName != configuration.ParametersName;
            if ((_isCreatingNewConfiguration || isNameChanged) && _distructInteractionService.IsConfigurationExist(fullCurrentSetFolderPath, clumppConfigurationName, configuration.ParametersName))
            {
                _messageService.ShowWarning($"Configuration with name \"{configuration.ParametersName}\" already exists. Please choose a different name.");
                return;
            }

            try
            {
                if (configuration.NUMPOPS != PredefinedPopCount)
                {
                    var result = _messageService.ShowExpandedQuetion("Changing value of populations may cause Distruct to malfunction. Are you sure you want to proceed with the current value? (“No” - restore default value and continue.)");

                    if (result == false)
                    {
                        configuration.NUMPOPS = PredefinedPopCount;
                        NUMPOPS = PredefinedPopCount;
                    }
                    else if (result == null) return;
                }
                if (configuration.NUMINDS != PredefinedIndvCount)
                {
                    var result = _messageService.ShowExpandedQuetion("Changing value of individuals may cause Distruct to malfunction. Are you sure you want to proceed with the current value? (“No” - restore default value and continue.)");

                    if (result == false)
                    {
                        configuration.NUMINDS = PredefinedIndvCount;
                        NUMINDS = PredefinedIndvCount;
                    }
                    else if (result == null) return;
                }

                _wasSaved = false;

                if (_isCreatingNewConfiguration)
                {
                    await CreateNewConfigurationAsync(configuration, clumppConfigurationName, fullCurrentSetFolderPath);
                }
                else
                {
                    bool shouldBeSaved = await UpdateExistingConfigurationAsync(configuration, clumppConfigurationName, fullCurrentSetFolderPath);

                    if (!shouldBeSaved) return;
                }

                _wasSaved = true;
                _savedConfigurationName = configuration.ParametersName;
                _isCreatingNewConfiguration = false;

                // optional files were copied into the configuration folder - show the stored paths
                INFILE_LABEL_ATOP = configuration.INFILE_LABEL_ATOP;
                INFILE_LABEL_BELOW = configuration.INFILE_LABEL_BELOW;
                _changesTracker.TakeModelSnapshot(configuration);
                ApplySavedColors(fullCurrentSetFolderPath, clumppConfigurationName, configuration.ParametersName);
            }
            catch (Exception ex)
            {
                _messageService.ShowError($"An error occurred while saving the configuration \"{configuration.ParametersName}\": {ex.Message}");
            }
            finally
            {
                StartDistructAsyncCommand.NotifyCanExecuteChanged();
            }
        }
        private bool CanSaveChanges()
        {
            var configurationParameters = GetConfigurationParameters();

            return CurrentSet != null &&
                   CurrentCLUMPPConfigurationModel != null &&
                   !HasErrors &&
                   !string.IsNullOrEmpty(configurationParameters.ParametersName) &&
                   (_changesTracker.HasChanges(configurationParameters) || AreColorsChanged);
        }

        /// <summary>Loads the stored colors of the configuration as both the current and the saved state.</summary>
        private void ApplySavedColors(string fullSetFolderPath, string clumppConfigurationName, string configurationName)
        {
            var configurationFolder = DistructInteractionService.GetConfigurationFolderPath(fullSetFolderPath, clumppConfigurationName, configurationName);
            var stored = DistructInteractionService.LoadColorSettings(configurationFolder);

            _savedColorSettings = stored;
            _colorSettings = stored.Clone();
            _savedClustPermFilePath = DistructInteractionService.GetStoredClustPermFilePath(configurationFolder, stored);
            INFILE_CLUST_PERM = _savedClustPermFilePath;
        }

        private void ResetColors()
        {
            _savedColorSettings = new DistructColorSettings();
            _colorSettings = new DistructColorSettings();
            _savedClustPermFilePath = string.Empty;
            INFILE_CLUST_PERM = string.Empty;
        }
        private async Task CreateNewConfigurationAsync(DistructConfigurationModel configuration, string clumppConfigurationName, string fullCurrentSetFolderPath)
        {
            _distructInteractionService.PrepareDistructDirectory(fullCurrentSetFolderPath);

            await _distructInteractionService.PrepareConfiguration(fullCurrentSetFolderPath, clumppConfigurationName, configuration, INFILE_CLUST_PERM, _colorSettings);

            _savedConfigurationParametersItems.Add(configuration);
            RebuildConfigurationParametersItems();

            SetField(ref _selectedConfigurationParameters, configuration, nameof(SelectedConfigurationParameters));

            _messageService.ShowInformation($"Configuration \"{configuration.ParametersName}\" was successfully created.");
        }
        private async Task<bool> UpdateExistingConfigurationAsync(DistructConfigurationModel configuration, string clumppConfigurationName, string fullCurrentSetFolderPath)
        {
            if (CurrentSet == null) return false;

            if (CurrentCLUMPPConfigurationModel == null) return false;

            if (!_distructInteractionService.IsConfigurationExist(fullCurrentSetFolderPath, clumppConfigurationName, _savedConfigurationName))
            {
                _messageService.ShowError($"Configuration with name \"{_savedConfigurationName}\" was not found. Unable to save changes.");
                return false;
            }

            if (_savedConfigurationName != configuration.ParametersName)
            {
                bool clustPermUnchanged = string.Equals(INFILE_CLUST_PERM, _savedClustPermFilePath, StringComparison.OrdinalIgnoreCase);

                await _distructInteractionService.RenameConfiguration(fullCurrentSetFolderPath, clumppConfigurationName, _savedConfigurationName, configuration.ParametersName);

                // the stored permutation file moved together with the configuration folder
                if (clustPermUnchanged && !string.IsNullOrEmpty(_savedClustPermFilePath))
                {
                    var newFolder = DistructInteractionService.GetConfigurationFolderPath(fullCurrentSetFolderPath, clumppConfigurationName, configuration.ParametersName);
                    _savedClustPermFilePath = DistructInteractionService.GetStoredClustPermFilePath(newFolder, _savedColorSettings);
                    INFILE_CLUST_PERM = _savedClustPermFilePath;
                }
            }

            if (_changesTracker.HasChanges(configuration) || AreColorsChanged)
            {
                await _distructInteractionService.PrepareConfiguration(fullCurrentSetFolderPath, clumppConfigurationName, configuration, INFILE_CLUST_PERM, _colorSettings);
            }

            var item = _savedConfigurationParametersItems.FirstOrDefault(x => x.ParametersName == _savedConfigurationName);
            if (item != null)
            {
                item.ParametersName = configuration.ParametersName;
                RebuildConfigurationParametersItems();
                SelectedConfigurationParameters = item;
            }

            _messageService.ShowInformation($"Configuration \"{configuration.ParametersName}\" was successfully updated.");
            return true;
        }
        #endregion

        #region Distruct execution methods
        private async Task StartDistructAsync()
        {
            if (CurrentSet == null ||
                CurrentCLUMPPConfigurationModel == null ||
                !_wasSaved ||
                _distructInteractionService.IsRunning ||
                SelectedConfigurationParameters == null ||
                HasErrorsFor(nameof(KFrom)) ||
                HasErrorsFor(nameof(KTo)))
                return;

            int kFrom = KFrom;
            int kTo = KTo;
            var configurationName = _savedConfigurationName;
            var clumppConfigurationName = CurrentCLUMPPConfigurationModel.ParametersName;

            var currentSet = CurrentSet;
            var setName = currentSet.Name;
            var fullCurrentSetFolderPath = Path.Combine(_fullProjectFolderPath, setName);

            var clusterColorItems = GetColors(_savedColorSettings, _changesTracker.GetSnapshot()?.PRINT_COLOR_BREWER == true);

            try
            {
                _distructCompleted = false;
                DistructStopped = false;

                DistructProgress = 0;
                DistructProgressText = $"[{setName}|{_savedConfigurationName}] In progress... 0%";
                IsRunning = true;

                await _distructInteractionService.StartExecution(configurationName, kFrom, kTo, fullCurrentSetFolderPath, clumppConfigurationName, _savedClustPermFilePath, clusterColorItems, _changesTracker.GetSnapshot()?.GRAYSCALE ?? GRAYSCALE, _coresCount);
                _distructCompleted = true;

                WorkflowState.MarkProcessedAndRefreshStage(currentSet, ProcessingStage);
                await _setConfigurationService.SaveConfigFileAsync(fullCurrentSetFolderPath, currentSet);
                RebuildKForExportItems(KFrom, KTo);

                DistructProgress = 100;
                DistructProgressText = $"[{setName}|{_savedConfigurationName}] Completed";
            }
            catch (OperationCanceledException)
            {
                DistructProgressText = $"[{setName}|{_savedConfigurationName}] Stopped at {DistructProgress:F0}%";
            }
            catch (Exception ex)
            {
                DistructStopped = true;
                _messageService.ShowError($"An error occurred while running Distruct for set {setName}. {ex.Message}. See logs for details.");
                DistructProgressText = $"[{setName}] Stopped by error at {DistructProgress:F0}%";
            }
            finally
            {
                StopDistructCommand.NotifyCanExecuteChanged();
                IsRunning = false;
                if (DistructStopped)
                {
                    _distructInteractionService.DeleteResults(fullCurrentSetFolderPath, clumppConfigurationName, configurationName);
                }
            }
        }
        private bool CanStartDistruct()
        {
            return CurrentSet != null &&
                   CurrentCLUMPPConfigurationModel != null &&
                   _wasSaved &&
                   !_distructInteractionService.IsRunning &&
                   SelectedConfigurationParameters != null &&
                   !HasErrorsFor(nameof(KFrom)) &&
                   !HasErrorsFor(nameof(KTo)) &&
                   KFrom > 0 &&
                   KTo > 0 &&
                   (WorkflowState.CanChangeActiveSet != null && WorkflowState.CanChangeActiveSet());
        }

        private void StopDistruct()
        {
            DistructStopped = true;
            DistructProgressText = $"[{CurrentSet?.Name}|{_savedConfigurationName}] Stopping...";
            _distructInteractionService.StopExecution();
        }
        private bool CanStopDistruct()
        {
            return _distructInteractionService.IsRunning;
        }
        #endregion

        private DistructConfigurationModel GetConfigurationParameters()
        {
            return new DistructConfigurationModel
            {
                ParametersName = ConfigurationName,
                INFILE_LABEL_ATOP = INFILE_LABEL_ATOP,
                INFILE_LABEL_BELOW = INFILE_LABEL_BELOW,
                NUMPOPS = NUMPOPS,
                NUMINDS = NUMINDS,
                PRINT_INDIVS = PRINT_INDIVS,
                PRINT_LABEL_ATOP = PRINT_LABEL_ATOP,
                PRINT_LABEL_BELOW = PRINT_LABEL_BELOW,
                PRINT_SEP = PRINT_SEP,
                FONTHEIGHT = FONTHEIGHT,
                DIST_ABOVE = DIST_ABOVE,
                DIST_BELOW = DIST_BELOW,
                BOXHEIGHT = BOXHEIGHT,
                INDIVWIDTH = INDIVWIDTH,
                ORIENTATION = SelectedOrientation,
                XORIGIN = XORIGIN,
                YORIGIN = YORIGIN,
                XSCALE = XSCALE,
                YSCALE = YSCALE,
                ANGLE_LABEL_ATOP = ANGLE_LABEL_ATOP,
                ANGLE_LABEL_BELOW = ANGLE_LABEL_BELOW,
                LINEWIDTH_RIM = LINEWIDTH_RIM,
                LINEWIDTH_SEP = LINEWIDTH_SEP,
                LINEWIDTH_IND = LINEWIDTH_IND,
                GRAYSCALE = GRAYSCALE,
                ECHO_DATA = ECHO_DATA,
                REPRINT_DATA = REPRINT_DATA,
                PRINT_INFILE_NAME = PRINT_INFILE_NAME,
                PRINT_COLOR_BREWER = PRINT_COLOR_BREWER
            };
        }
        private void SetConfigurationParameters(DistructConfigurationModel configuration)
        {
            ConfigurationName = configuration.ParametersName;
            INFILE_LABEL_ATOP = configuration.INFILE_LABEL_ATOP;
            INFILE_LABEL_BELOW = configuration.INFILE_LABEL_BELOW;
            NUMPOPS = configuration.NUMPOPS;
            NUMINDS = configuration.NUMINDS;
            PRINT_INDIVS = configuration.PRINT_INDIVS;
            PRINT_LABEL_ATOP = configuration.PRINT_LABEL_ATOP;
            PRINT_LABEL_BELOW = configuration.PRINT_LABEL_BELOW;
            PRINT_SEP = configuration.PRINT_SEP;
            FONTHEIGHT = configuration.FONTHEIGHT;
            DIST_ABOVE = configuration.DIST_ABOVE;
            DIST_BELOW = configuration.DIST_BELOW;
            BOXHEIGHT = configuration.BOXHEIGHT;
            INDIVWIDTH = configuration.INDIVWIDTH;
            SelectedOrientation = configuration.ORIENTATION;
            XORIGIN = configuration.XORIGIN;
            YORIGIN = configuration.YORIGIN;
            XSCALE = configuration.XSCALE;
            YSCALE = configuration.YSCALE;
            ANGLE_LABEL_ATOP = configuration.ANGLE_LABEL_ATOP;
            ANGLE_LABEL_BELOW = configuration.ANGLE_LABEL_BELOW;
            LINEWIDTH_RIM = configuration.LINEWIDTH_RIM;
            LINEWIDTH_SEP = configuration.LINEWIDTH_SEP;
            LINEWIDTH_IND = configuration.LINEWIDTH_IND;
            GRAYSCALE = configuration.GRAYSCALE;
            ECHO_DATA = configuration.ECHO_DATA;
            REPRINT_DATA = configuration.REPRINT_DATA;
            PRINT_INFILE_NAME = configuration.PRINT_INFILE_NAME;
            PRINT_COLOR_BREWER = configuration.PRINT_COLOR_BREWER;
        }
    }
}
