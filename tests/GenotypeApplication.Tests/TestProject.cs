using GenotypeApplication.Constants;
using GenotypeApplication.Models.Project;
using GenotypeApplication.Models.Structure;
using GenotypeApplication.Services;
using GenotypeApplication.Services.Application_configuration.External_program_interaction;
using GenotypeApplication.Services.Application_configuration.Logger;
using GenotypeApplication.Services.Set;
using System.IO;

namespace GenotypeApplication.Tests
{
    /// <summary>
    /// A temporary project folder with one parameter set prepared the same way the application does it.
    /// </summary>
    public sealed class TestProject : IDisposable
    {
        public const int Populations = 3;
        public const int Individuals = 30;
        public const int Loci = 15;
        public const string DataFileName = "data.txt";

        /// <summary>Temporary folder with the project and the input files (outside of the project).</summary>
        public string RootFolder { get; }
        public string ProjectFolder { get; }
        public DirectoryService DirectoryService { get; } = new();
        public FileService FileService { get; } = new();
        public LoggerService Logger { get; }
        public SetConfigurationService SetService { get; } = new();

        public TestProject()
        {
            RootFolder = Path.Combine(Path.GetTempPath(), "GenotypeApplicationTests", Guid.NewGuid().ToString("N")[..8]);
            ProjectFolder = Path.Combine(RootFolder, "Project");
            Directory.CreateDirectory(ProjectFolder);
            Logger = new LoggerService { ProjectPath = ProjectFolder };
        }

        public string SetFolder(string setName) => Path.Combine(ProjectFolder, setName);

        public ProgramLogger LoggerFor(SetProcessingStage stage, string setName)
        {
            Logger.SetName = setName;
            return Logger.CreateLogger(stage);
        }

        /// <summary>Three populations of diploid individuals (two rows per individual) with overlapping allele frequencies.</summary>
        public static string WriteDataFile(string folder)
        {
            var random = new Random(1);
            var lines = new List<string>();

            // overlapping allele frequencies, so that replicate runs differ in Ln P(Data)
            int[] alleles = { 100, 108, 116, 124, 132 }; // microsatellite-like allele sizes
            double[][] frequencies =
            {
                new[] { 0.50, 0.25, 0.10, 0.10, 0.05 },
                new[] { 0.05, 0.10, 0.50, 0.25, 0.10 },
                new[] { 0.10, 0.05, 0.10, 0.25, 0.50 }
            };

            int Draw(int pop)
            {
                double x = random.NextDouble(), sum = 0;
                for (int a = 0; a < alleles.Length; a++)
                {
                    sum += frequencies[pop][a];
                    if (x < sum) return alleles[a];
                }
                return alleles[^1];
            }

            for (int i = 0; i < Individuals; i++)
            {
                int pop = i * Populations / Individuals;
                for (int row = 0; row < 2; row++)
                    lines.Add($"ind{i} {pop + 1} {string.Join(' ', Enumerable.Range(0, Loci).Select(_ => Draw(pop)))}");
            }

            var path = Path.Combine(folder, DataFileName);
            File.WriteAllLines(path, lines);
            return path;
        }

        public static DataFileFormatModel DataFormat() => new()
        {
            Label = true,
            PopData = true,
            NumInds = Individuals,
            NumLoci = Loci,
            Ploidy = 2,
            Missing = -9
        };

        public static StructureMainParametersModel MainParameters(int burnIn = 1000, int numReps = 3000) => new()
        {
            INFILE = DataFileName,
            BURNIN = burnIn,
            NumReps = numReps
        };

        /// <summary>Creates a set with Structure parameter files and the data file.</summary>
        public async Task<SetModel> CreateSetAsync(string name = "Set1", int burnIn = 1000, int numReps = 3000)
        {
            var setFolder = SetFolder(name);
            SetService.Create(setFolder);

            var set = new SetModel { Name = name, CreatedAt = DateTime.Now };
            await SetService.SaveConfigFileAsync(setFolder, set);

            var structure = new StructureInteractionService(DirectoryService, FileService, LoggerFor(SetProcessingStage.Structure, name));
            structure.PrepareStructureDirectory(setFolder);

            var dataFolder = Path.Combine(RootFolder, "input");
            Directory.CreateDirectory(dataFolder);
            structure.PrepareInputDataFile(setFolder, WriteDataFile(dataFolder));

            await structure.PrepareParameterFiles(setFolder, DataFormat(), MainParameters(burnIn, numReps), new StructureExtraParametersModel());
            return set;
        }

        public void Dispose()
        {
            // set GENOTYPE_KEEP_TEST_DATA=1 to inspect the files of a failed test
            if (Environment.GetEnvironmentVariable("GENOTYPE_KEEP_TEST_DATA") == "1") return;

            try { Directory.Delete(RootFolder, recursive: true); }
            catch (Exception) { /* files may still be locked by a killed process */ }
        }
    }
}
