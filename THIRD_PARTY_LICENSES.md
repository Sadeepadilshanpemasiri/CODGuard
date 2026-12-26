# Third-party dependency licenses

Direct package references are pinned in the project files. The Phase 5 additions supplement the previous dependency inventory. Release packaging must include the applicable full notices and license texts from the exact dependency graph.

## Direct dependencies

| Dependency | Version | License | Source |
|---|---:|---|---|
| .NET / WPF | 10 LTS | MIT source; runtime redistribution terms and included notices apply | [WPF](https://github.com/dotnet/wpf), [runtime](https://github.com/dotnet/runtime) |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.10 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.10) |
| Microsoft.Extensions.DependencyInjection | 10.0.10 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection/10.0.10) |
| SQLitePCLRaw.bundle_e_sqlite3 | 3.0.5 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/3.0.5) |
| ClosedXML | 0.105.1 | MIT | [NuGet](https://www.nuget.org/packages/ClosedXML/0.105.1) |
| xunit.v3 | 3.2.2 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/xunit.v3/3.2.2) |
| xunit.runner.visualstudio | 3.1.5 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/xunit.runner.visualstudio/3.1.5) |
| Microsoft.NET.Test.Sdk | 18.0.1 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/18.0.1) |

EF Core's original transitive SQLitePCLRaw.lib.e_sqlite3 2.1.11 was rejected by NuGet auditing due to [GHSA-2m69-gcr7-jv3q](https://github.com/advisories/GHSA-2m69-gcr7-jv3q). The explicit bundle resolves native SQLite 3.53.4, and restore, audit and integration tests succeeded with that version.

## Application dependency graph (29 packages)

| Package | Resolved version | License |
|---|---|---|
| ClosedXML | 0.105.1 | MIT |
| ClosedXML.Parser | 2.0.0 | MIT |
| DocumentFormat.OpenXml | 3.1.1 | MIT |
| DocumentFormat.OpenXml.Framework | 3.1.1 | MIT |
| ExcelNumberFormat | 1.1.0 | MIT |
| RBush.Signed | 4.0.0 | MIT |
| SixLabors.Fonts | 1.0.0 | Apache-2.0 |
| Microsoft.Data.Sqlite.Core | 10.0.10 | MIT |
| Microsoft.EntityFrameworkCore.Abstractions | 10.0.10 | MIT |
| Microsoft.EntityFrameworkCore.Analyzers | 10.0.10 | MIT |
| Microsoft.EntityFrameworkCore.Relational | 10.0.10 | MIT |
| Microsoft.EntityFrameworkCore.Sqlite.Core | 10.0.10 | MIT |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.10 | MIT |
| Microsoft.EntityFrameworkCore | 10.0.10 | MIT |
| Microsoft.Extensions.Caching.Abstractions | 10.0.10 | MIT |
| Microsoft.Extensions.Caching.Memory | 10.0.10 | MIT |
| Microsoft.Extensions.Configuration.Abstractions | 10.0.10 | MIT |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.10 | MIT |
| Microsoft.Extensions.DependencyInjection | 10.0.10 | MIT |
| Microsoft.Extensions.DependencyModel | 10.0.10 | MIT |
| Microsoft.Extensions.Logging.Abstractions | 10.0.10 | MIT |
| Microsoft.Extensions.Logging | 10.0.10 | MIT |
| Microsoft.Extensions.Options | 10.0.10 | MIT |
| Microsoft.Extensions.Primitives | 10.0.10 | MIT |
| SQLite | 3.53.4 | Public domain ([license](https://www.nuget.org/packages/SQLite/3.53.4/License)) |
| SQLitePCLRaw.bundle_e_sqlite3 | 3.0.5 | Apache-2.0 |
| SQLitePCLRaw.config.e_sqlite3 | 3.0.5 | Apache-2.0 |
| SQLitePCLRaw.core | 3.0.5 | Apache-2.0 |
| SQLitePCLRaw.provider.e_sqlite3 | 3.0.5 | Apache-2.0 |

## Test-only additional dependencies (23 packages)

| Package | Resolved version | License |
|---|---|---|
| Microsoft.ApplicationInsights | 2.23.0 | MIT |
| Microsoft.Bcl.AsyncInterfaces | 6.0.0 | MIT |
| Microsoft.CodeCoverage | 18.0.1 | MIT |
| Microsoft.NET.Test.Sdk | 18.0.1 | MIT |
| Microsoft.Testing.Extensions.Telemetry | 1.9.1 | MIT |
| Microsoft.Testing.Extensions.TrxReport.Abstractions | 1.9.1 | MIT |
| Microsoft.Testing.Platform.MSBuild | 1.9.1 | MIT |
| Microsoft.Testing.Platform | 1.9.1 | MIT |
| Microsoft.TestPlatform.ObjectModel | 18.0.1 | MIT |
| Microsoft.TestPlatform.TestHost | 18.0.1 | MIT |
| Microsoft.Win32.Registry | 5.0.0 | MIT |
| Newtonsoft.Json | 13.0.3 | MIT |
| System.IO.Packaging | 8.0.1 | MIT |
| xunit.analyzers | 1.27.0 | Apache-2.0 |
| xunit.runner.visualstudio | 3.1.5 | Apache-2.0 |
| xunit.v3.assert | 3.2.2 | Apache-2.0 |
| xunit.v3.common | 3.2.2 | Apache-2.0 |
| xunit.v3.core.mtp-v1 | 3.2.2 | Apache-2.0 |
| xunit.v3.extensibility.core | 3.2.2 | Apache-2.0 |
| xunit.v3.mtp-v1 | 3.2.2 | Apache-2.0 |
| xunit.v3.runner.common | 3.2.2 | Apache-2.0 |
| xunit.v3.runner.inproc.console | 3.2.2 | Apache-2.0 |
| xunit.v3 | 3.2.2 | Apache-2.0 |

Test-only packages, including testing telemetry support, are part of the development tools and do not enter the desktop application's dependency graph. The EF analyzers are build-time assets.

## Planned packages

- [LiveCharts2 WPF](https://www.nuget.org/packages/LiveChartsCore.SkiaSharpView.WPF/2.0.5) — MIT; charts. Review SkiaSharp and other native dependencies before adding.

Update this inventory after every package change and perform final redistribution and attribution review during Phase 6.

Phase 3 reuses ClosedXML, the existing .NET CSV parser and SQLite/EF Core stack. No NuGet packages were introduced.

# Phase 5 additions

| Dependency | Version | License | Use |
|---|---|---|---|
| PDFsharp | 6.2.4 | MIT | PDF document creation from WPF-rendered pages |
| System.Security.Cryptography.ProtectedData | 10.0.10 | MIT | Windows current-user protection for local trial state |

PDFsharp is pinned to the specific MIT-licensed release. [PDFsharp 6.2.4 NuGet metadata](https://www.nuget.org/packages/PDFsharp/6.2.4) · [ProtectedData NuGet metadata](https://www.nuget.org/packages/System.Security.Cryptography.ProtectedData/10.0.10)

