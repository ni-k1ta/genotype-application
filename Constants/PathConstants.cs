using System.IO;

namespace GenotypeApplication.Constants
{
    public static class PathConstants
    {
        public const string APPLICATION_FOLDER_NAME = "GenotypeApplication";

        public static readonly string DEFAULT_DOCUMENTS_PATH = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        /// <summary>Default location of new projects: Documents\GenotypeApplication\Projects.</summary>
        public static readonly string PROJECT_DEFAULT_PATH = Path.Combine(DEFAULT_DOCUMENTS_PATH, APPLICATION_FOLDER_NAME, "Projects");

        /// <summary>Per-user application data (the program folder may be read-only, e.g. in Program Files).</summary>
        public static readonly string APPLICATION_DATA_PATH = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), APPLICATION_FOLDER_NAME);
        public static readonly string RECENT_PROJECTS_FILE_DEFAULT_PATH = Path.Combine(APPLICATION_DATA_PATH, "recent_projects.json");

        /// <summary>Location used by versions 1.x (next to the executable).</summary>
        public static readonly string LEGACY_RECENT_PROJECTS_FILE_PATH = Path.Combine(AppContext.BaseDirectory, "recent_projects.json");

        public static readonly string EXTERNAL_PROGRAMS_DEFAULT_FOLDER_PATH = Path.Combine(AppContext.BaseDirectory, "External programs");
    }
}
