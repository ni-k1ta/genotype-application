using GenotypeApplication.Constants;
using GenotypeApplication.MVVM.Infrastructure;

namespace GenotypeApplication.Models.Project
{
    public class SetModel : ViewModelBase
    {
        private string _name = string.Empty;

        private bool _isStructureProcessed = false;
        private bool _isStructureHarvesterProcessed = false;
        private bool _isCLUMPPProcessed = false;
        private bool _isDistructProcessed = false;

        private bool _isCurrent;

        public string Name
        {
            get => _name;
            set { if (SetField(ref _name, value)) OnPropertyChanged(nameof(ToolTipText)); }
        }

        /// <summary>True if any stage after <paramref name="stage"/> has been processed.</summary>
        public bool HasLaterStagesProcessed(SetProcessingStage stage) => stage switch
        {
            SetProcessingStage.Structure => IsStructureHarvesterProcessed || IsCLUMPPProcessed || IsDistructProcessed,
            SetProcessingStage.StructureHarvester => IsCLUMPPProcessed || IsDistructProcessed,
            SetProcessingStage.CLUMPP => IsDistructProcessed,
            _ => false
        };

        public bool IsStructureProcessed
        {
            get => _isStructureProcessed;
            set { SetField(ref _isStructureProcessed, value); }
        }
        public bool IsStructureHarvesterProcessed
        {
            get => _isStructureHarvesterProcessed;
            set { SetField(ref _isStructureHarvesterProcessed, value); }
        }
        public bool IsCLUMPPProcessed
        {
            get => _isCLUMPPProcessed;
            set { SetField(ref _isCLUMPPProcessed, value); }
        }
        public bool IsDistructProcessed
        {
            get => _isDistructProcessed;
            set { SetField(ref _isDistructProcessed, value); }
        }

        public bool IsCurrent
        {
            get => _isCurrent;
            set { SetField(ref _isCurrent, value); }
        }

        #region Description (helps to tell sets apart)
        private DateTime? _createdAt;
        private DateTime? _lastRunAt;
        private string _summary = string.Empty;
        private string _note = string.Empty;
        private string? _copiedFrom;

        public DateTime? CreatedAt
        {
            get => _createdAt;
            set { if (SetField(ref _createdAt, value)) OnPropertyChanged(nameof(ToolTipText)); }
        }
        /// <summary>Time of the last Structure run.</summary>
        public DateTime? LastRunAt
        {
            get => _lastRunAt;
            set { if (SetField(ref _lastRunAt, value)) OnPropertyChanged(nameof(ToolTipText)); }
        }
        /// <summary>Short description of the Structure parameters (K range, run length, model).</summary>
        public string Summary
        {
            get => _summary;
            set { if (SetField(ref _summary, value ?? string.Empty)) OnPropertyChanged(nameof(ToolTipText)); }
        }
        /// <summary>User note.</summary>
        public string Note
        {
            get => _note;
            set { if (SetField(ref _note, value ?? string.Empty)) OnPropertyChanged(nameof(ToolTipText)); }
        }
        /// <summary>Name of the set this set was duplicated from.</summary>
        public string? CopiedFrom
        {
            get => _copiedFrom;
            set { if (SetField(ref _copiedFrom, value)) OnPropertyChanged(nameof(ToolTipText)); }
        }

        [System.Text.Json.Serialization.JsonIgnore]
        public string ToolTipText
        {
            get
            {
                var lines = new List<string> { Name };
                if (!string.IsNullOrWhiteSpace(Summary)) lines.Add(Summary);
                if (!string.IsNullOrWhiteSpace(CopiedFrom)) lines.Add($"Copy of: {CopiedFrom}");
                if (CreatedAt != null) lines.Add($"Created: {CreatedAt:g}");
                if (LastRunAt != null) lines.Add($"Last Structure run: {LastRunAt:g}");
                if (!string.IsNullOrWhiteSpace(Note)) lines.Add($"Note: {Note}");
                return string.Join(Environment.NewLine, lines);
            }
        }
        #endregion

        public void MarkAsProcessedForStage(SetProcessingStage stage)
        {
            switch (stage)
            {
                case SetProcessingStage.Structure:
                    IsStructureProcessed = true;
                    break;
                case SetProcessingStage.StructureHarvester:
                    IsStructureHarvesterProcessed = true;
                    break;
                case SetProcessingStage.CLUMPP:
                    IsCLUMPPProcessed = true;
                    break;
                case SetProcessingStage.Distruct:
                    IsDistructProcessed = true;
                    break;
            }
        }

        public void MarkAsUnprocessedForStage(SetProcessingStage stage)
        {
            switch (stage)
            {
                case SetProcessingStage.Structure:
                    IsStructureProcessed = false;
                    break;
                case SetProcessingStage.StructureHarvester:
                    IsStructureHarvesterProcessed = false;
                    break;
                case SetProcessingStage.CLUMPP:
                    IsCLUMPPProcessed = false;
                    break;
                case SetProcessingStage.Distruct:
                    IsDistructProcessed = false;
                    break;
            }
        }

        public bool IsAvailableForStage(SetProcessingStage stage)
        {
            return stage switch
            {
                SetProcessingStage.Structure => true,
                SetProcessingStage.StructureHarvester => IsStructureProcessed,
                SetProcessingStage.CLUMPP => IsStructureHarvesterProcessed,
                SetProcessingStage.Distruct => IsCLUMPPProcessed,
                _ => false
            };
        }
    }
}
