using GenotypeApplication.Interfaces.MVVM;
using GenotypeApplication.Models.Distruct;
using GenotypeApplication.MVVM.Infrastructure;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

namespace GenotypeApplication.View_models.External_programs_tabs
{
    public class ColorBrewerConfigurationVM : ViewModelBase, IWindowAware
    {
        private ColorBrewerScheme? _selectedScheme;
        private int _kMax;

        public int KMax
        {
            get => _kMax;
            set { SetField(ref _kMax, value); }
        }

        public List<ColorBrewerScheme> AvailableSchemes { get; }

        public ColorBrewerScheme? SelectedScheme
        {
            get => _selectedScheme;
            set
            {
                if (SetField(ref _selectedScheme, value))
                {
                    RebuildItems();
                }
            }
        }

        public ObservableCollection<ClusterColorItem> Items { get; } = new();

        public ICommand SaveColorBrewerConfigurationCommand { get; }

        /// <param name="savedFamily">Previously selected scheme family (e.g. "Set1").</param>
        public ColorBrewerConfigurationVM(int kMax, IWindowService windowService, string? savedFamily = null)
        {
            KMax = kMax;
            AvailableSchemes = ColorBrewerData.GetAvailableSchemes(kMax);

            _selectedScheme = AvailableSchemes.FirstOrDefault(s => s.Family == savedFamily) ?? AvailableSchemes.FirstOrDefault();

            RebuildItems();

            _windowService = windowService;
            SaveColorBrewerConfigurationCommand = new RelayCommand(execute => SaveColorBrewerConfiguration());
        }

        private readonly IWindowService _windowService;
        private WeakReference<Window>? _currentWindowRef;

        private void RebuildItems()
        {
            Items.Clear();
            if (SelectedScheme == null) return;

            var colorNames = SelectedScheme.GetColorNames(KMax);
            for (int i = 0; i < colorNames.Count; i++)
            {
                Items.Add(new ClusterColorItem
                {
                    ClusterIndex = i + 1,
                    ColorName = colorNames[i]
                });
            }
        }

        private void SaveColorBrewerConfiguration()
        {
            if (_currentWindowRef != null && _currentWindowRef.TryGetTarget(out var window))
            {
                _windowService.CloseDialogWindow(window, true);
            }
        }

        public void SetCurrentWindow(Window window)
        {
            _currentWindowRef = new WeakReference<Window>(window);
        }
    }
}
