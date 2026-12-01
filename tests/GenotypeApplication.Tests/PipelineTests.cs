using GenotypeApplication.Constants;
using GenotypeApplication.Models;
using GenotypeApplication.Models.CLUMPP;
using GenotypeApplication.Models.Distruct;
using GenotypeApplication.Services.Application_configuration.External_program_interaction;
using System.Diagnostics;
using System.IO;

namespace GenotypeApplication.Tests
{
    /// <summary>
    /// Runs the bundled external programs (Structure, Structure Harvester, CLUMPP, Distruct, Ghostscript)
    /// through the application services on a small synthetic data set.
    /// </summary>
    [Collection("External programs")]
    public class PipelineTests
    {
        private const string SetName = "Set1";

        private static StructureInteractionService Structure(TestProject project, string setName = SetName) =>
            new(project.DirectoryService, project.FileService, project.LoggerFor(SetProcessingStage.Structure, setName));

        private static StructureHarvesterInteractionService Harvester(TestProject project, string setName = SetName) =>
            new(project.DirectoryService, project.FileService, project.LoggerFor(SetProcessingStage.StructureHarvester, setName));

        private static CLUMPPInteractionService Clumpp(TestProject project, string setName = SetName) =>
            new(project.DirectoryService, project.FileService, project.LoggerFor(SetProcessingStage.CLUMPP, setName));

        private static DistructInteractionService Distruct(TestProject project, string setName = SetName) =>
            new(project.DirectoryService, project.FileService, project.LoggerFor(SetProcessingStage.Distruct, setName));

        private static async Task RunStructureAndHarvesterAsync(TestProject project, int kFrom = 1, int kTo = 3, int iterations = 2)
        {
            await project.CreateSetAsync(SetName);
            var setFolder = project.SetFolder(SetName);

            await Structure(project).StartExecution(kFrom, kTo, iterations, setFolder, coresCount: 4);

            var harvester = Harvester(project);
            harvester.PrepareStructureHarvesterDirectory(setFolder);
            await harvester.StartExecution(setFolder, evannoParam: true, clumppOutputParam: true);
        }

        private static async Task<CLUMPPConfigurationModel> RunClumppAsync(TestProject project, string configurationName = "cfg", int kFrom = 2, int kTo = 3)
        {
            var setFolder = project.SetFolder(SetName);
            var clumpp = Clumpp(project);
            var configuration = new CLUMPPConfigurationModel { ParametersName = configurationName, R = 2, M = 1 };

            clumpp.PrepareCLUMPPDirectory(setFolder);
            await clumpp.PrepareConfiguration(setFolder, configuration, isPop: true, popCount: TestProject.Populations, isIndv: true, indvCount: TestProject.Individuals);
            await clumpp.StartExecution(configurationName, isPop: true, isIndv: true, kFrom, kTo, setFolder, coresCount: 4);
            return configuration;
        }

        #region Structure

        [Fact]
        public async Task Structure_RunsAllUnitsAndReportsCompleteState()
        {
            using var project = new TestProject();
            await project.CreateSetAsync(SetName);
            var setFolder = project.SetFolder(SetName);
            var structure = Structure(project);

            double lastProgress = 0;
            structure.ProgressChanged += p => lastProgress = p;

            await structure.StartExecution(1, 3, 2, setFolder, coresCount: 4);

            var state = structure.GetResultsState(setFolder, 1, 3, 2);
            Assert.True(state.IsComplete);
            Assert.Equal(6, state.CompletedUnits);
            Assert.Equal(100, lastProgress, 3);
            Assert.False(structure.IsRunning);

            // every run (also the parallel replicates of one K) uses its own random seed
            var seeds = Directory.GetFiles(Path.Combine(setFolder, "Structure", "Results"), "*_f")
                .Select(f => StructureInteractionService.ReadParametersUsedInRun(f)!["SEED"])
                .ToList();
            Assert.Equal(6, seeds.Distinct().Count());

            // the requested range is stored, so it can be restored after an interruption
            Assert.Equal(new StructureInteractionService.RunSettings(1, 3, 2), structure.LoadRunSettings(setFolder));

            // unit logs are assembled into the stage log
            var log = Directory.GetFiles(Path.Combine(setFolder, "Structure"), "log_*.txt").Single();
            Assert.Contains("===== K=3, i=2 =====", File.ReadAllText(log));
        }

        [Fact]
        public async Task Structure_ResumeComputesOnlyMissingOrIncompleteRuns()
        {
            using var project = new TestProject();
            await project.CreateSetAsync(SetName);
            var setFolder = project.SetFolder(SetName);
            var results = Path.Combine(setFolder, "Structure", "Results");
            var structure = Structure(project);

            await structure.StartExecution(1, 3, 2, setFolder, coresCount: 4);

            // simulate an interrupted run: one result missing, one cut off while being written
            File.Delete(Path.Combine(results, "outfile_K2-i1_f"));
            var truncated = Path.Combine(results, "outfile_K3-i2_f");
            var text = File.ReadAllText(truncated);
            File.WriteAllText(truncated, text[..(text.Length / 2)]);

            var state = structure.GetResultsState(setFolder, 1, 3, 2);
            Assert.True(state.IsPartial);
            Assert.Equal(4, state.CompletedUnits);

            var untouched = Path.Combine(results, "outfile_K1-i1_f");
            var untouchedTime = File.GetLastWriteTimeUtc(untouched);

            await structure.StartExecution(1, 3, 2, setFolder, coresCount: 4, resume: true);

            Assert.True(structure.GetResultsState(setFolder, 1, 3, 2).IsComplete);
            Assert.Equal(untouchedTime, File.GetLastWriteTimeUtc(untouched));
            Assert.True(StructureInteractionService.IsResultFileComplete(truncated));
        }

        [Fact]
        public async Task Structure_ResultsWithOtherParametersAreNotReused()
        {
            using var project = new TestProject();
            await project.CreateSetAsync(SetName);
            var setFolder = project.SetFolder(SetName);
            var structure = Structure(project);

            await structure.StartExecution(1, 2, 1, setFolder, coresCount: 2);
            Assert.True(structure.GetResultsState(setFolder, 1, 2, 1).IsComplete);

            // the user changes the run length
            await structure.PrepareParameterFiles(setFolder, TestProject.DataFormat(), TestProject.MainParameters(burnIn: 1500), new());

            Assert.Equal(0, structure.GetResultsState(setFolder, 1, 2, 1).CompletedUnits);
        }

        [Fact]
        public async Task Structure_ResumeWithExtendedRangeReusesExistingRuns()
        {
            using var project = new TestProject();
            await project.CreateSetAsync(SetName);
            var setFolder = project.SetFolder(SetName);
            var structure = Structure(project);

            await structure.StartExecution(1, 2, 2, setFolder, coresCount: 4);

            var state = structure.GetResultsState(setFolder, 1, 3, 2);
            Assert.Equal(4, state.CompletedUnits);
            Assert.Equal(6, state.TotalUnits);

            await structure.StartExecution(1, 3, 2, setFolder, coresCount: 4, resume: true);
            Assert.True(structure.GetResultsState(setFolder, 1, 3, 2).IsComplete);
        }

        [Fact]
        public async Task Structure_StopKillsProcessesAndLeavesNoPartialResults()
        {
            using var project = new TestProject();
            await project.CreateSetAsync(SetName, burnIn: 50_000, numReps: 1_000_000);
            var setFolder = project.SetFolder(SetName);
            var structure = Structure(project);

            var run = structure.StartExecution(2, 3, 2, setFolder, coresCount: 4);
            await Task.Delay(2000);
            Assert.True(structure.IsRunning);

            structure.StopExecution();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

            Assert.False(structure.IsRunning);
            Assert.Equal(0, structure.GetResultsState(setFolder, 2, 3, 2).CompletedUnits);
            Assert.Empty(Directory.GetFiles(Path.Combine(setFolder, "Structure", "Results"), "*_f"));

            await Task.Delay(500);
            Assert.DoesNotContain(Process.GetProcessesByName("structure"), IsFromExternalPrograms);
        }

        [Fact]
        public async Task Structure_FailedRunIsReportedAsError()
        {
            using var project = new TestProject();
            await project.CreateSetAsync(SetName);
            var setFolder = project.SetFolder(SetName);

            // Structure exits with an error when the data file doesn't match the parameters
            File.WriteAllText(Path.Combine(setFolder, "Structure", TestProject.DataFileName), "broken");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Structure(project).StartExecution(1, 2, 1, setFolder, coresCount: 2));
            Assert.Contains("Structure failed", ex.Message);
        }

        private static bool IsFromExternalPrograms(Process process)
        {
            try { return process.MainModule?.FileName.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase) == true; }
            catch (Exception) { return false; }
        }

        #endregion

        #region Structure Harvester

        [Fact]
        public async Task Harvester_ProducesEvannoAndClumppFiles()
        {
            using var project = new TestProject();
            await RunStructureAndHarvesterAsync(project);

            var setFolder = project.SetFolder(SetName);
            Assert.True(StructureHarvesterInteractionService.HasEvannoResults(setFolder));
            Assert.Equal((true, true), Harvester(project).LoadConfiguration(setFolder));
            Assert.Equal(TestProject.Populations, Harvester(project).GetPopulationsCountFromResults(setFolder));
        }

        [Fact]
        public async Task Harvester_EvannoWithTooFewKValuesIsAnError()
        {
            using var project = new TestProject();
            await project.CreateSetAsync(SetName);
            var setFolder = project.SetFolder(SetName);
            await Structure(project).StartExecution(1, 2, 2, setFolder, coresCount: 4);

            var harvester = Harvester(project);
            harvester.PrepareStructureHarvesterDirectory(setFolder);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => harvester.StartExecution(setFolder, evannoParam: true, clumppOutputParam: true));
            Assert.Contains("Evanno", ex.Message);
        }

        #endregion

        #region CLUMPP

        [Fact]
        public async Task Clumpp_RepeatedRunsKeepOneHighestValueLinePerDataType()
        {
            using var project = new TestProject();
            await RunStructureAndHarvesterAsync(project);
            var setFolder = project.SetFolder(SetName);

            // repeated runs must not accumulate lines, and parallel pop/ind runs must not lose any
            for (int run = 0; run < 3; run++)
                await RunClumppAsync(project);

            var resultsFolder = Path.Combine(setFolder, "CLUMPP", "cfg", "Results");
            foreach (var k in new[] { 2, 3 })
            {
                var lines = File.ReadAllLines(Path.Combine(resultsFolder, CLUMPPInteractionService.GetHighestValueFileName(k)))
                                .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();

                Assert.Equal(2, lines.Count);
                Assert.Single(lines, l => l.StartsWith("Pop:"));
                Assert.Single(lines, l => l.StartsWith("Ind:"));
                Assert.True(File.Exists(Path.Combine(resultsFolder, $"K{k}.popq")));
                Assert.True(File.Exists(Path.Combine(resultsFolder, $"K{k}.indq")));

                // the permuted data (printed by default) of every run is kept instead of being overwritten
                Assert.True(File.Exists(Path.Combine(resultsFolder, $"K{k}.popq.perm_datafile")));
                Assert.True(File.Exists(Path.Combine(resultsFolder, $"K{k}.indq.perm_datafile")));
            }

            // the temporary working folders of the runs are removed
            Assert.Empty(Directory.GetDirectories(resultsFolder));
            Assert.False(File.Exists(Path.Combine(setFolder, "CLUMPP", "cfg", "perm.perm_datafile")));

            var (_, isPop, isIndv, kStart, kEnd) = await Clumpp(project).LoadConfiguration(setFolder, "cfg");
            Assert.True(isPop && isIndv);
            Assert.Equal((2, 3), (kStart, kEnd));
        }

        [Fact]
        public async Task Clumpp_NarrowerRangeRemovesResultsOutsideIt()
        {
            using var project = new TestProject();
            await RunStructureAndHarvesterAsync(project);
            await RunClumppAsync(project, kFrom: 2, kTo: 3);
            await RunClumppAsync(project, kFrom: 2, kTo: 2);

            var resultsFolder = Path.Combine(project.SetFolder(SetName), "CLUMPP", "cfg", "Results");
            Assert.Empty(Directory.GetFiles(resultsFolder, "K3*"));
        }

        [Fact]
        public async Task Clumpp_MissingInputIsReportedAsError()
        {
            using var project = new TestProject();
            await RunStructureAndHarvesterAsync(project);

            // K=5 was not computed by Structure
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RunClumppAsync(project, kFrom: 5, kTo: 5));
            Assert.Contains("K=5", ex.Message);
        }

        #endregion

        #region Distruct and Ghostscript

        private static async Task<(DistructInteractionService distruct, string setFolder)> PrepareDistructAsync(TestProject project, DistructColorSettings? colors = null)
        {
            await RunStructureAndHarvesterAsync(project);
            await RunClumppAsync(project);

            var setFolder = project.SetFolder(SetName);
            var distruct = Distruct(project);
            distruct.PrepareDistructDirectory(setFolder);
            await distruct.PrepareConfiguration(setFolder, "cfg", new DistructConfigurationModel { ParametersName = "plot", NUMPOPS = TestProject.Populations, NUMINDS = TestProject.Individuals }, string.Empty, colors);
            return (distruct, setFolder);
        }

        [Fact]
        public async Task Distruct_ProducesPlotsWithStoredColorsAndExportsAllK()
        {
            using var project = new TestProject();
            var colors = new DistructColorSettings
            {
                CustomColors =
                {
                    new ClusterColorItem { ClusterIndex = 1, ColorName = "red", GrayscaleValue = 0.2 },
                    new ClusterColorItem { ClusterIndex = 2, ColorName = "green", GrayscaleValue = 0.4 },
                    new ClusterColorItem { ClusterIndex = 3, ColorName = "blue", GrayscaleValue = 0.6 }
                }
            };
            var (distruct, setFolder) = await PrepareDistructAsync(project, colors);

            // the colors are stored with the configuration
            var configurationFolder = DistructInteractionService.GetConfigurationFolderPath(setFolder, "cfg", "plot");
            var stored = DistructInteractionService.LoadColorSettings(configurationFolder);
            Assert.True(stored.IsSameAs(colors));

            await distruct.StartExecution("plot", 2, 3, setFolder, "cfg", string.Empty, stored.CustomColors, isGrayscale: false, coresCount: 2);

            var resultsFolder = DistructInteractionService.GetResultsFolderPath(setFolder, "cfg", "plot");
            Assert.All(new[] { 2, 3 }, k => Assert.True(new FileInfo(Path.Combine(resultsFolder, $"K{k}.ps")).Length > 0));
            Assert.Contains("2 green", File.ReadAllText(Path.Combine(configurationFolder, DistructConstants.DISTRUCT_CLUST_PERM_FOLDER, "clust_k2.perm")));

            var (_, kFrom, kTo) = await distruct.LoadConfigurationAsync(setFolder, "cfg", "plot");
            Assert.Equal((2, 3), (kFrom, kTo));

            // export of all K into a folder chosen by the user
            var exportFolder = Path.Combine(project.ProjectFolder, "my export");
            var output = await distruct.ExportResultsAsync(setFolder, "cfg", "plot", DistructConstants.OutputFormat.Png | DistructConstants.OutputFormat.Pdf, new[] { 2, 3 }, exportFolder);

            Assert.Equal(exportFolder, output);
            foreach (var k in new[] { 2, 3 })
            {
                Assert.True(new FileInfo(Path.Combine(exportFolder, $"cfg_plot_K{k}.png")).Length > 0);
                Assert.True(new FileInfo(Path.Combine(exportFolder, $"cfg_plot_K{k}.pdf")).Length > 0);
            }

            // default folder
            var defaultOutput = await distruct.ExportResultsAsync(setFolder, "cfg", "plot", DistructConstants.OutputFormat.Jpeg, new[] { 3 });
            Assert.True(File.Exists(Path.Combine(defaultOutput, "cfg_plot_K3.jpg")));
        }

        [Fact]
        public async Task Distruct_PreviewProducesImagesAndCleansUp()
        {
            using var project = new TestProject();
            var (distruct, setFolder) = await PrepareDistructAsync(project);

            var images = new List<PreviewItem>();
            await distruct.GeneratePreviewsForRangeAsync(setFolder, "cfg", "plot", 2, 3, string.Empty, null, false,
                new SynchronousProgress<PreviewItem>(images.Add), CancellationToken.None);

            Assert.Equal(new[] { 2, 3 }, images.Select(i => i.K));
            Assert.All(images, i => Assert.True(i.Image.PixelWidth > 0));
            Assert.False(Directory.Exists(Path.Combine(DistructInteractionService.GetConfigurationFolderPath(setFolder, "cfg", "plot"), "tmp")));
        }

        [Fact]
        public async Task Distruct_MissingClumppResultIsReportedAsError()
        {
            using var project = new TestProject();
            var (distruct, setFolder) = await PrepareDistructAsync(project);

            // K=4 was not processed by CLUMPP
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                distruct.StartExecution("plot", 4, 4, setFolder, "cfg", string.Empty, null, false, coresCount: 1));
            Assert.Contains("K=4", ex.Message);
        }

        [Fact]
        public async Task Distruct_ResavingConfigurationWithLabelFilesWorks()
        {
            using var project = new TestProject();
            var (distruct, setFolder) = await PrepareDistructAsync(project);

            var labels = Path.Combine(project.ProjectFolder, "labels.txt");
            File.WriteAllLines(labels, new[] { "1 PopA", "2 PopB", "3 PopC" });

            var configuration = new DistructConfigurationModel { ParametersName = "plot", NUMPOPS = TestProject.Populations, NUMINDS = TestProject.Individuals, INFILE_LABEL_BELOW = labels, PRINT_LABEL_BELOW = true };
            await distruct.PrepareConfiguration(setFolder, "cfg", configuration, string.Empty);
            Assert.Equal(Path.Combine("Optional", "labels.txt"), configuration.INFILE_LABEL_BELOW);

            // saving again with the stored (relative) path used to fail with "file not found"
            var (loaded, _, _) = await distruct.LoadConfigurationAsync(setFolder, "cfg", "plot");
            loaded.FONTHEIGHT = 8;
            await distruct.PrepareConfiguration(setFolder, "cfg", loaded, string.Empty);

            await distruct.StartExecution("plot", 2, 2, setFolder, "cfg", string.Empty, null, false, coresCount: 1);
            Assert.True(new FileInfo(Path.Combine(DistructInteractionService.GetResultsFolderPath(setFolder, "cfg", "plot"), "K2.ps")).Length > 0);
        }

        #endregion

        private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
        {
            public void Report(T value) => handler(value);
        }
    }
}
