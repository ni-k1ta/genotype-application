# Genotype Application

[![Release](https://img.shields.io/github/v/release/ni-k1ta/genotype-application)](https://github.com/ni-k1ta/genotype-application/releases/latest)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

A Windows desktop application that automates population structure analysis of genotype data. It wraps the standard command-line toolchain — **STRUCTURE → Structure Harvester → CLUMPP → Distruct** — in a single project-based GUI: from loading a data file to exporting the final bar plot.

> Developed as a bachelor's thesis at Brno University of Technology (VUT), within the Automation and Measurement Technology study programme.
>
> **Note:** the version developed and submitted as part of the bachelor's thesis is [v1.0.0](https://github.com/ni-k1ta/genotype-application/releases/tag/v1.0.0). All later versions (v1.1.0 and newer) are independent improvements made after the thesis and are not part of it.

## Features

- **Input file detection** — automatically recognizes the STRUCTURE data file layout (ploidy, marker/locus rows, label, population, flag, location and phenotype columns, missing value code) and highlights the detected regions in a data viewer.
- **Projects and parameter sets** — work is organized into projects (`.aproj`) with multiple named parameter sets; each set tracks which pipeline stages have been completed.
- **STRUCTURE** — full main / extra parameter editor (ancestry and allele frequency models, burn-in and MCMC lengths, K range, iterations per K), runs executed in parallel on a configurable number of CPU cores.
- **Structure Harvester** — Evanno method (ΔK) with built-in charts to choose the optimal K.
- **CLUMPP** — alignment of replicate runs with selectable algorithm (FullSearch / Greedy / LargeKGreedy) and multiple saved configurations.
- **Distruct** — bar plot generation with per-cluster color assignment, ColorBrewer palettes, layout options, preview and export to PNG, JPEG, BMP or PDF (via Ghostscript).
- Progress tracking, cancellation and a log panel for every external program.

## Requirements

- Windows 10 or 11 (x64)
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

## Installation

Download the archive from the [latest release](https://github.com/ni-k1ta/genotype-application/releases/latest), extract it and run `GenotypeApplication.exe`.

The `External programs` folder must stay next to the executable — the application invokes the bundled tools from there.

## Workflow

1. Create a project and choose its location and the number of CPU cores to use.
2. Load a genotype data file; review and correct the detected format.
3. Create a parameter set and run **STRUCTURE** over the desired K range.
4. Run **Structure Harvester** and pick K using the Evanno ΔK chart.
5. Align the replicate runs with **CLUMPP**.
6. Configure colors and layout in **Distruct**, preview and export the plot.

Recently opened projects are listed on the start screen (`recent_projects.json` next to the executable).

## Bundled external programs

| File | Program |
| --- | --- |
| `structure.exe` | [STRUCTURE](https://web.stanford.edu/group/pritchardlab/structure.html) — Bayesian clustering of individuals |
| `structureHarvester.exe` | [Structure Harvester](https://github.com/dentearl/structureHarvester) — Evanno ΔK method |
| `CLUMPP.exe` | [CLUMPP](https://rosenberglab.stanford.edu/clumpp.html) — alignment of replicate cluster runs |
| `distructWindows1.1.exe` | [Distruct](https://rosenberglab.stanford.edu/distruct.html) — cluster membership plots |
| `gswin64c.exe`, `gsdll64.dll` | [Ghostscript](https://www.ghostscript.com/) — PostScript to image / PDF conversion |
| `vcruntime140.dll`, `vcruntime140_1.dll`, `msvcp140.dll` | [Microsoft Visual C++ Redistributable](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist) runtime required by Ghostscript (app-local deployment) |

These programs are distributed by their respective authors under their own licenses.

## Building from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download) or newer.

```powershell
dotnet build GenotypeApplication.csproj -c Release
dotnet run --project GenotypeApplication.csproj
```

Dependencies: [Extended.Wpf.Toolkit](https://github.com/xceedsoftware/wpftoolkit), [gong-wpf-dragdrop](https://github.com/punker76/gong-wpf-dragdrop), [Microsoft.Xaml.Behaviors.Wpf](https://github.com/microsoft/XamlBehaviorsWpf), [OxyPlot](https://github.com/oxyplot/oxyplot).

## License

The source code of this application is licensed under the [MIT License](LICENSE). The bundled external programs in `External programs/` are not covered by this license.
