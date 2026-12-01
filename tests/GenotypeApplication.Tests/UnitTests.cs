using GenotypeApplication.Constants;
using GenotypeApplication.Models;
using GenotypeApplication.Models.Distruct;
using GenotypeApplication.Models.Project;
using GenotypeApplication.Models.Structure;
using GenotypeApplication.Models.Structure.Data_file;
using GenotypeApplication.MVVM.Validation;
using GenotypeApplication.Services.Application_configuration;
using GenotypeApplication.Services.Application_configuration.External_program_interaction;
using GenotypeApplication.Services.MVVM;
using GenotypeApplication.Services.Parsers;
using GenotypeApplication.Services.Project;
using GenotypeApplication.Services.Set;
using GenotypeApplication.View_models.External_programs_tabs;
using System.Globalization;
using System.IO;

namespace GenotypeApplication.Tests
{
    public class ParameterFileTests
    {
        [Fact]
        public void ParametersRoundTripIndependentlyOfCulture()
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                // decimal comma cultures must not leak into the parameter files
                CultureInfo.CurrentCulture = new CultureInfo("cs-CZ");

                var model = new DistructConfigurationModel { NUMPOPS = 3, INDIVWIDTH = 2.25, PRINT_INDIVS = false, FONTHEIGHT = 7.5 };
                var lines = DefineParameterModelConverter.GetFormatedLines(model, "#define").ToList();

                Assert.Contains("#define INDIVWIDTH 2.25", lines);
                Assert.Contains("#define PRINT_INDIVS 0", lines);

                var loaded = new DistructConfigurationModel();
                DefineParameterModelConverter.PopulateModelFromLines(loaded, lines, "#define");

                Assert.Equal(3, loaded.NUMPOPS);
                Assert.Equal(2.25, loaded.INDIVWIDTH);
                Assert.Equal(7.5, loaded.FONTHEIGHT);
                Assert.False(loaded.PRINT_INDIVS);
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }
    }

    public class StructureResultFileTests
    {
        private const string CompleteFileEnd =
            "Values of parameters used in structure:\n" +
            "DATAFILE=data.txt,\tOUTFILE=x,\tNUMINDS=20,\tMAXPOPS=2,\tBURNIN=100,\tNUMREPS=200,\tALPHA=1.0000,\tPHASEINFO=0\tLOCPRIOR=0, \tSEED=12345,\t\n" +
            "[STRAT parameters]:    NUMSIMSTATS=1000,\n";

        [Fact]
        public void CompleteAndTruncatedFilesAreRecognized()
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            try
            {
                var complete = Path.Combine(folder, "complete_f");
                File.WriteAllText(complete, "Run parameters:\n...\n" + CompleteFileEnd);
                Assert.True(StructureInteractionService.IsResultFileComplete(complete));

                var truncated = Path.Combine(folder, "truncated_f");
                File.WriteAllText(truncated, "Run parameters:\n...\nValues of parameters used in structure:\nDATAFILE=data.txt,");
                Assert.False(StructureInteractionService.IsResultFileComplete(truncated));

                Assert.False(StructureInteractionService.IsResultFileComplete(Path.Combine(folder, "missing_f")));

                var parameters = StructureInteractionService.ReadParametersUsedInRun(complete)!;
                Assert.Equal("2", parameters["MAXPOPS"]);
                Assert.Equal("1.0000", parameters["ALPHA"]);
                Assert.Equal("0", parameters["PHASEINFO"]);
                Assert.Equal("0", parameters["LOCPRIOR"]);
            }
            finally { Directory.Delete(folder, true); }
        }
    }

    public class EvannoTests
    {
        [Fact]
        public void ParsesEvannoFileAndFindsOptimalK()
        {
            using var project = new TestProject();
            var resultsFolder = StructureHarvesterInteractionService.GetResultsFolderPath(project.SetFolder("Set1"));
            Directory.CreateDirectory(resultsFolder);
            File.WriteAllLines(Path.Combine(resultsFolder, StructureHarvesterInteractionService.EVANNO_FILE_NAME), new[]
            {
                "# K\tReps\tmean est. LnP(Data)\tstdev est. LnP(Data)\tLn'(K)\t|Ln''(K)|\tDelta K",
                "1\t3\t-500.1\t0.5\tNA\tNA\tNA",
                "2\t3\t-300.0\t1.2\t200.1\t150.0\t125.0",
                "3\t3\t-250.0\t4.0\t50.0\t30.0\t7.5",
                "4\t3\t-245.0\t9.0\t5.0\tNA\tNA"
            });

            var data = new EvannoResultsParser().Parse(project.SetFolder("Set1"));

            Assert.Equal(4, data.Count);
            Assert.Null(data[0].DeltaK);
            Assert.Equal(2, ChartsBuilderService.GetOptimalK(data));

            var (_, _, _, deltaK) = new ChartsBuilderService().BuildCharts(data);
            // guide line and marker at the optimal K
            var line = Assert.Single(deltaK.Annotations.OfType<OxyPlot.Annotations.LineAnnotation>());
            Assert.Equal(2, line.X);
            var marker = Assert.Single(deltaK.Annotations.OfType<OxyPlot.Annotations.PointAnnotation>());
            Assert.Equal(2, marker.X);
        }

        [Fact]
        public void NoOptimalKWithoutDeltaK()
        {
            Assert.Null(ChartsBuilderService.GetOptimalK(new[] { new Models.Structure_Harvester.EvannoParametersModel { K = 1 } }));
        }
    }

    public class ValidatorTests
    {
        [Theory]
        [InlineData("Set_1", true)]
        [InlineData("run(2)-#3", true)]
        [InlineData("", false)]
        [InlineData("with space", false)]
        [InlineData("dir/name", false)]
        [InlineData("1234567890123456789012345678901", false)]
        public void NameValidator(string name, bool valid) => Assert.Equal(valid, new NameTextValidator().Validate(name).IsValid);

        [Theory]
        [InlineData(2, 5, 2, 5, true)]
        [InlineData(3, 2, 1, 10, false)]
        [InlineData(1, 5, 2, 5, false)]
        [InlineData(2, 6, 2, 5, false)]
        public void KRangeValidator(int from, int to, int min, int max, bool valid) =>
            Assert.Equal(valid, new KRangeValidator().Validate((from, to, min, max)).IsValid);
    }

    public class SetConfigurationTests
    {
        [Fact]
        public async Task DuplicateCopiesParametersWithoutResults()
        {
            using var project = new TestProject();
            var source = await project.CreateSetAsync("Set1");
            source.Note = "admixture model";
            source.IsStructureProcessed = true;

            var results = Path.Combine(project.SetFolder("Set1"), "Structure", "Results");
            Directory.CreateDirectory(results);
            File.WriteAllText(Path.Combine(results, "outfile_K1-i1_f"), "x");

            var newName = project.SetService.GetUniqueSetName(project.ProjectFolder, "Set1");
            Assert.Equal("Set1_2", newName);

            var copy = await project.SetService.DuplicateSetAsync(project.ProjectFolder, source, newName);

            Assert.Equal("Set1_2", copy.Name);
            Assert.Equal("Set1", copy.CopiedFrom);
            Assert.Equal("admixture model", copy.Note);
            Assert.False(copy.IsStructureProcessed);
            Assert.True(File.Exists(Path.Combine(project.SetFolder(newName), "Structure", "mainparams")));
            Assert.True(File.Exists(Path.Combine(project.SetFolder(newName), "Structure", TestProject.DataFileName)));
            Assert.False(Directory.Exists(Path.Combine(project.SetFolder(newName), "Structure", "Results")));

            // the copy is loaded with the project
            var (sets, allOk) = await project.SetService.LoadSetsList(project.ProjectFolder);
            Assert.True(allOk);
            Assert.Contains(sets, s => s.Name == "Set1_2" && s.CopiedFrom == "Set1");

            Assert.Equal("Set1_3", project.SetService.GetUniqueSetName(project.ProjectFolder, "Set1"));
        }

        [Fact]
        public async Task DuplicateForHarvesterKeepsStructureResults()
        {
            using var project = new TestProject();
            var source = await project.CreateSetAsync("Set1");
            source.IsStructureProcessed = true;
            source.IsStructureHarvesterProcessed = true;

            var results = Path.Combine(project.SetFolder("Set1"), "Structure", "Results");
            Directory.CreateDirectory(results);
            File.WriteAllText(Path.Combine(results, "outfile_K1-i1_f"), "x");

            var copy = await project.SetService.DuplicateSetAsync(project.ProjectFolder, source, "Copy", SetProcessingStage.Structure);

            Assert.True(copy.IsStructureProcessed);
            Assert.False(copy.IsStructureHarvesterProcessed);
            Assert.True(File.Exists(Path.Combine(project.SetFolder("Copy"), "Structure", "Results", "outfile_K1-i1_f")));
        }

        [Fact]
        public void UniqueNameRespectsMaximumLength()
        {
            using var project = new TestProject();
            var name = project.SetService.GetUniqueSetName(project.ProjectFolder, new string('a', 30));
            Assert.Equal(30, name.Length);
            Assert.EndsWith("_2", name);
            Assert.True(new NameTextValidator().Validate(name).IsValid);
        }

        [Fact]
        public async Task ResetLaterStagesRemovesOnlyLaterResults()
        {
            using var project = new TestProject();
            var set = await project.CreateSetAsync("Set1");
            set.IsStructureProcessed = set.IsStructureHarvesterProcessed = set.IsCLUMPPProcessed = set.IsDistructProcessed = true;

            var setFolder = project.SetFolder("Set1");
            string Touch(params string[] parts)
            {
                var path = Path.Combine(new[] { setFolder }.Concat(parts).ToArray());
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "x");
                return path;
            }

            var structureResult = Touch("Structure", "Results", "outfile_K1-i1_f");
            var harvesterResult = Touch("Structure Harvester", "Results", "evanno.txt");
            var clumppParameters = Touch("CLUMPP", "cfg", "cfg_pop");
            var clumppResult = Touch("CLUMPP", "cfg", "Results", "K2.popq");
            var distructParameters = Touch("Distruct", "cfg", "plot", "plot");
            var distructResult = Touch("Distruct", "cfg", "plot", "Results", "K2.ps");
            var exported = Touch("Distruct", "cfg", "plot", "Results", "Exported", "K2.png");

            await project.SetService.ResetLaterStagesAsync(project.ProjectFolder, set, SetProcessingStage.StructureHarvester);

            Assert.True(File.Exists(structureResult));
            Assert.True(File.Exists(harvesterResult));
            Assert.True(File.Exists(clumppParameters));      // configurations are kept
            Assert.False(File.Exists(clumppResult));
            Assert.True(File.Exists(distructParameters));
            Assert.False(File.Exists(distructResult));
            Assert.True(File.Exists(exported));              // exported images are kept

            Assert.True(set.IsStructureProcessed && set.IsStructureHarvesterProcessed);
            Assert.False(set.IsCLUMPPProcessed || set.IsDistructProcessed);
        }

        [Fact]
        public void LaterStagesDetection()
        {
            var set = new SetModel { IsStructureProcessed = true, IsStructureHarvesterProcessed = true };
            Assert.True(set.HasLaterStagesProcessed(SetProcessingStage.Structure));
            Assert.False(set.HasLaterStagesProcessed(SetProcessingStage.StructureHarvester));

            set.Note = "note";
            set.Summary = "K 1-5";
            Assert.Contains("Note: note", set.ToolTipText);
            Assert.Contains("K 1-5", set.ToolTipText);
        }
    }

    public class RecentProjectsTests
    {
        [Fact]
        public void LegacyFileIsMigratedToUserFolder()
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            try
            {
                var legacy = Path.Combine(folder, "program", "recent_projects.json");
                var current = Path.Combine(folder, "appdata", "GenotypeApplication", "recent_projects.json");
                Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
                File.WriteAllText(legacy, "[{\"Name\":\"P1\",\"Path\":\"C:\\\\Projects\"}]");

                var service = new RecentProjectsService(current, legacy);

                Assert.Single(service.GetRecentProjects(), p => p.Name == "P1");
                Assert.True(File.Exists(current));
                Assert.False(File.Exists(legacy));

                service.AddProject(new ProjectConfigurationModel { Name = "P2", Path = folder });
                Assert.Contains("P2", File.ReadAllText(current));
            }
            finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void DefaultLocationsAreOutsideTheProgramFolder()
        {
            Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), PathConstants.PROJECT_DEFAULT_PATH);
            Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), PathConstants.RECENT_PROJECTS_FILE_DEFAULT_PATH);
        }
    }

    public class DistructColorTests
    {
        [Fact]
        public void ColorDialogStartsFromSavedColors()
        {
            var saved = new List<ClusterColorItem>
            {
                new() { ClusterIndex = 1, ColorName = "green", GrayscaleValue = 0.9 },
                new() { ClusterIndex = 2, ColorName = "not_a_color", GrayscaleValue = 0.1 }
            };

            var vm = new DistructColorsConfigurationVM(3, false, null!, saved);

            Assert.Equal(3, vm.Items.Count);
            Assert.Equal("green", vm.Items[0].ColorName);
            Assert.Equal(0.9, vm.Items[0].GrayscaleValue);
            Assert.Equal("blue", vm.Items[1].ColorName);   // unknown name - default color of the cluster
            Assert.Equal("yellow", vm.Items[2].ColorName); // not saved - default color
        }

        [Fact]
        public void ColorBrewerDialogRestoresScheme()
        {
            var vm = new ColorBrewerConfigurationVM(5, null!, "Set1");
            Assert.Equal("Set1", vm.SelectedScheme?.Family);
            Assert.Equal("Set1_5_qual_5", vm.Items.Last().ColorName);
        }

        [Fact]
        public void ColorSettingsComparison()
        {
            var a = new DistructColorSettings { ColorBrewerFamily = "Set1", CustomColors = { new() { ClusterIndex = 1, ColorName = "red" } } };
            var b = a.Clone();
            Assert.True(a.IsSameAs(b));

            b.CustomColors[0].ColorName = "blue";
            Assert.False(a.IsSameAs(b));
            Assert.Equal("red", a.CustomColors[0].ColorName); // the clone is independent
        }
    }

    public class DataFormatDetectionTests
    {
        [Fact]
        public void DetectsFormatOfSyntheticDataFile()
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            try
            {
                var path = TestProject.WriteDataFile(folder);
                var table = new DataTableModel(new DataTableParser().Parse(path));

                var format = new DataFormatDetectionService().StartFormatDetection(table);

                var detected = $"inds={format.NumInds} loci={format.NumLoci} ploidy={format.Ploidy} label={format.Label} pop={format.PopData} flag={format.PopFlag} loc={format.LocData} pheno={format.Phenotype} extra={format.ExtraCols} onerow={format.OneRowPerInd} missing={format.Missing} markers={format.MarkerNames}";
                Assert.True(format.NumLoci == TestProject.Loci, detected);
                Assert.Equal(TestProject.Individuals, format.NumInds);
                Assert.Equal(TestProject.Loci, format.NumLoci);
                Assert.Equal(2, format.Ploidy);
                Assert.True(format.Label);
                Assert.True(format.PopData);
                Assert.False(format.OneRowPerInd);
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
