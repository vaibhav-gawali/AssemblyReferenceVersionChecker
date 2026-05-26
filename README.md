# AssemblyReferenceVersionChecker

`AssemblyReferenceVersionChecker` is a command-line utility for .NET developers that scans a directory to find which assemblies reference a specific DLL and reports the version of that reference.

This tool is useful for dependency auditing, troubleshooting version conflicts, and planning upgrades in large codebases.

## Features

-   Scans for both **.NET Framework** and modern **.NET (Core, 5+)** assemblies.
-   Recursively scans a directory for `.dll` and `.exe` files.
-   Safely inspects assembly metadata using the modern `MetadataLoadContext` API.
-   Identifies all assemblies that have a **direct or indirect** reference to a specified target DLL.
-   Reports the exact version of the referenced DLL found at the end of each dependency chain.
-   Distinguishes between "Direct" and "Indirect" references in the output.
-   Handles circular dependencies and reports multiple versions if different dependency paths lead to them.
-   Ignores non-.NET binaries (native/COM) and resource-only assemblies.
-   Provides verbose console output of the scanning process.
-   Optionally exports findings to a CSV file for analysis.

## Requirements

-   .NET 10.0 SDK and Runtime.

## Usage

The tool is invoked from the command line with two required arguments and one optional argument.

```sh
AssemblyReferenceVersionChecker.exe <path_to_scan> <target_dll_name> [path_to_csv_output]
```

### Arguments

1.  `path_to_scan`: The absolute path to the directory you want to scan recursively.
2.  `target_dll_name`: The name of the DLL you are searching for (e.g., `MyCustomLib.dll`).
3.  `path_to_csv_output` (Optional): The full path where a CSV report of the findings should be saved.

### Example

```sh
# Scan the C:\MyProject\bin directory for references to Newtonsoft.Json.dll
# and save the results to a CSV file.

eferences_report.csv"
```

### Sample Output

```
=== AssemblyReferenceVersionChecker ===
Start Time (UTC): 2023-10-28 10:00:00Z

Root directory      : C:\MyProject\bin
Target DLL          : Newtonsoft.Json.dll
CSV Output          : C:\Temp\references_report.csv
Recursive search    : Enabled
Ignore resource DLL : Enabled
Logging mode        : Verbose

... (scan progress) ...

=== Scan Summary ===
Total files scanned         : 150
Managed assemblies scanned  : 85
Native/COM binaries ignored : 15
Resource DLLs ignored       : 50
Unique assemblies with ref  : 3

=== Matching Assemblies ===
Assembly: C:\MyProject\bin\AnotherLibrary.dll
  -> References Newtonsoft.Json Version 11.0.2.0 (Direct)

Assembly: C:\MyProject\bin\MyWebApp.dll
  -> References Newtonsoft.Json Version 11.0.2.0 (Indirect)
  -> References Newtonsoft.Json Version 12.0.3.0 (Direct)

Assembly: C:\MyProject\bin\ServiceLayer.dll
  -> References Newtonsoft.Json Version 11.0.2.0 (Indirect)

=== End ===
```

## Building from Source

1.  Clone this repository.
2.  Open `AssemblyReferenceVersionChecker.sln` in Visual Studio.
3.  Build the solution for either `Debug` or `Release` configuration.
4.  The executable will be located in `AssemblyReferenceVersionChecker\bin\Debug` or `AssemblyReferenceVersionChecker\bin\Release`.
