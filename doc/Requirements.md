# Requirements

This document describes the functional and non-functional requirements for the AssemblyReferenceVersionChecker console tool.

## 1. Functional Requirements

- **FR1: Scan Directory:** The application MUST accept a directory path as a command-line argument and recursively scan it for files.
- **FR2: Identify Target DLL:** The application MUST accept the file name of a target DLL as a command-line argument.
- **FR3: Filter Assemblies:** The application MUST process only files with `.dll` and `.exe` extensions.
- **FR4: Detect .NET Assemblies:** The application MUST be able to distinguish between managed .NET assemblies and native/COM binaries.
- **FR5: Analyze References:** For each managed .NET assembly, the application MUST inspect its metadata to identify all referenced assemblies.
- **FR6: Match Target DLL:** The application MUST check if any referenced assembly matches the target DLL specified by the user. The match should be case-insensitive.
- **FR7: Report Findings:** If a match is found, the application MUST output the file path of the referencing assembly and the specific version of the referenced target DLL.
- **FR8: Console Output:** The application MUST display a summary of its operations and the detailed findings on the console.
- **FR9: CSV Export (Optional):** The application MUST, as an optional feature, accept a file path for a CSV report. If provided, it MUST write the findings into a CSV file with columns for the assembly path, the referenced assembly name, its version, and the reference type (Direct / Indirect).
- **FR12: Report Multiple Versions:** The application MUST be able to report multiple different versions of a target DLL if they are referenced by the same source assembly through different dependency paths.
- **FR13: Cross-Runtime Scanning:** The application MUST be able to inspect assemblies created for different .NET runtimes, including .NET Framework 4.x and modern .NET (Core / 5+).

## 2. Non-Functional Requirements

- **NFR1: Performance:** The application SHOULD process large directories with thousands of files in a reasonable amount of time. It uses reflection-only loading and memoization (caching) to optimize the dependency traversal.
- **NFR2: Safety & Security:** The application MUST NOT execute any code from the assemblies it is scanning. It should only read metadata. The use of an iterative, stack-based algorithm for dependency traversal prevents `StackOverflowException` errors, making it safe for deep or circular dependency graphs.
- **NFR3: Usability:** The application MUST be a command-line interface (CLI) tool that is easy to invoke from a script or terminal. It MUST provide clear usage instructions if invoked with invalid arguments.
- **NFR4: Compatibility:** The application MUST run on any machine with the .NET 8.0 runtime or later installed.
- **NFR5: Error Handling:** The application MUST handle common errors gracefully, such as a non-existent directory, and provide informative error messages. It MUST also catch and log any unexpected exceptions.
- **NFR6: Verbosity:** The application MUST provide verbose logging to the console, showing its progress and any warnings encountered during the scan.
