using GenotypeApplication.Constants;
using GenotypeApplication.Models.Structure;
using GenotypeApplication.MVVM.Infrastructure;

namespace GenotypeApplication.Models.CLUMPP
{
    public class CLUMPPConfigurationModel : ViewModelBase/*, IEquatable<CLUMPPConfigurationModel>*/
    {
        public CLUMPPConfigurationModel() { }
        public CLUMPPConfigurationModel(CLUMPPConfigurationModel other)
        {
            R = other.R;
            M = other.M;
            W = other.W;
            S = other.S;
            GREEDY_OPTION = other.GREEDY_OPTION;
            REPEATS = other.REPEATS;
            PERMUTATIONFILE = other.PERMUTATIONFILE;
            PRINT_PERMUTED_DATA = other.PRINT_PERMUTED_DATA;
            PRINT_EVERY_PERM = other.PRINT_EVERY_PERM;
            PRINT_RANDOM_INPUTORDER = other.PRINT_RANDOM_INPUTORDER;
            ORDER_BY_RUN = other.ORDER_BY_RUN;
        }

        private string _parametersName = string.Empty;
        public string ParametersName
        {
            get => _parametersName;
            set
            {
                SetField(ref _parametersName, value);
            }
        }


        private bool _isProcessed;
        public bool IsProcessed //создать подписку в DistructVM на это свойство, чтобы отображать только обработанные
        {
            get => _isProcessed;
            set => SetField(ref _isProcessed, value);
        }

        private bool _hasPopResults;
        public bool HasPopResults
        {
            get => _hasPopResults;
            set => SetField(ref _hasPopResults, value);
        }

        private bool _hasIndvResults;
        public bool HasIndvResults
        {
            get => _hasIndvResults;
            set => SetField(ref _hasIndvResults, value);
        }
        public bool IsAvailableForStage(SetProcessingStage stage)
        {
            return stage switch
            {
                SetProcessingStage.CLUMPP => true,
                SetProcessingStage.Distruct => IsProcessed && HasPopResults,
                _ => false
            };
        }


        private bool _dataType;
        [DefineParameterModel("DATATYPE")]
        public bool DATATYPE
        {
            get => _dataType;
            set => _dataType = value;
        }

        private const string _indFile = "K.indfile";
        [DefineParameterModel("INDFILE")]
        public string INDFILE => _indFile;

        private const string _popFile = "K.popfile";
        [DefineParameterModel("POPFILE")]
        public string POPFILE => _popFile;

        private const string _outFile = "K.indivq";
        [DefineParameterModel("OUTFILE")]
        public string OUTFILE => _outFile;

        private const string _miscFile = "K.miscfile";
        [DefineParameterModel("MISCFILE")]
        public string MISCFILE => _miscFile;

        private const int _k = 1;
        [DefineParameterModel("K")]
        public int K => _k;

        private int _c = 0;
        [DefineParameterModel("C")]
        public int C
        {
            get => _c;
            set => _c = value;
        }

        private int _r = 0;
        [DefineParameterModel("R")]
        public int R
        {
            get => _r;
            set => _r = value;
        }

        private int _m = 1;
        [DefineParameterModel("M")]
        public int M
        {
            get => _m;
            set => _m = value;
        }

        private bool _w;
        [DefineParameterModel("W")]
        public bool W
        {
            get => _w;
            set => _w = value;
        }

        private int _s = 1;
        [DefineParameterModel("S")]
        public int S
        {
            get => _s;
            set => _s = value;
        }

        private int _greedyOption = 1;
        [DefineParameterModel("GREEDY_OPTION")]
        public int GREEDY_OPTION
        {
            get => _greedyOption;
            set => _greedyOption = value;
        }

        private int _repeats = 1000;
        [DefineParameterModel("REPEATS")]
        public int REPEATS
        {
            get => _repeats;
            set => _repeats = value;
        }

        private string _permutationFile = string.Empty;
        [DefineParameterModel("PERMUTATIONFILE")]
        public string PERMUTATIONFILE
        {
            get => _permutationFile;
            set => _permutationFile = value;
        }

        private int _printPermutedData = 1;
        [DefineParameterModel("PRINT_PERMUTED_DATA")]
        public int PRINT_PERMUTED_DATA
        {
            get => _printPermutedData;
            set => _printPermutedData = value;
        }

        private const string _permutedDataFile = "perm.perm_datafile";
        [DefineParameterModel("PERMUTED_DATAFILE")]
        public string PERMUTED_DATAFILE => _permutedDataFile;

        private bool _printEveryPerm;
        [DefineParameterModel("PRINT_EVERY_PERM")]
        public bool PRINT_EVERY_PERM
        {
            get => _printEveryPerm;
            set => _printEveryPerm = value;
        }

        private const string _everyPermFile = "everyperm.every_permfile";
        [DefineParameterModel("EVERY_PERMFILE")]
        public string EVERY_PERMFILE => _everyPermFile;

        private bool _printRandomInputorder;
        [DefineParameterModel("PRINT_RANDOM_INPUTORDER")]
        public bool PRINT_RANDOM_INPUTORDER
        {
            get => _printRandomInputorder;
            set => _printRandomInputorder = value;
        }

        private const string _randomInputorderFile = "randomorder.random_inputorderfile";
        [DefineParameterModel("RANDOM_INPUTORDERFILE")]
        public string RANDOM_INPUTORDERFILE => _randomInputorderFile;

        private bool _overrideWarnings = true;
        [DefineParameterModel("OVERRIDE_WARNINGS")]
        public bool OVERRIDE_WARNINGS => _overrideWarnings;

        private int _orderByRun = 1;
        [DefineParameterModel("ORDER_BY_RUN")]
        public int ORDER_BY_RUN
        {
            get => _orderByRun;
            set => _orderByRun = value;
        }
    }
}
