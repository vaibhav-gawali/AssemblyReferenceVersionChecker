# High-Level Design

## 1. Overview

`AssemblyReferenceVersionChecker` is a console application built on **.NET 8.0**. Its primary function is to serve as a diagnostic tool for developers to audit DLL dependencies within a given file system directory. The architecture is designed to be simple, efficient, and safe, leveraging the **`MetadataLoadContext` API** to inspect assembly metadata without executing code. This allows the tool to safely inspect assemblies from different .NET runtimes, including both .NET Framework and modern .NET (Core, 5+).

The design follows the **Dependency Inversion Principle** by relying on abstractions for core components, making the system modular and testable.

## 2. Core Components

The application is composed of several key components, defined by interfaces and implemented as concrete classes.

### 2.1. Abstractions (Interfaces)

-   `IAssemblyReferenceScanner`: Defines the contract for the main scanning logic. It takes a directory path and a target DLL name and returns the results of the scan.
-   `ILogger`: Defines a contract for logging messages at different severity levels (Debug, Info, Warning, Error). This allows the logging mechanism to be swapped without changing the core scanning logic.
-   `IResultWriter`: Defines a contract for persisting the scan results. This allows for different output formats (e.g., CSV, JSON, XML) to be implemented.

### 2.2. Concrete Implementations

-   `Program`: The main entry point of the application. It is responsible for parsing command-line arguments, instantiating and orchestrating the core components, and printing the final results to the console.
-   `AssemblyReferenceScanner`: The concrete implementation of `IAssemblyReferenceScanner`. It uses a sophisticated two-pass, iterative algorithm to find all direct and indirect dependencies.
    -   **Pass 1 (Indexing):** It first walks the entire directory and indexes every managed assembly into a dictionary. To handle assemblies from different runtimes, it uses `System.Reflection.MetadataLoadContext` with a `PathAssemblyResolver`. The resolver is configured with the paths of all DLLs in the target directory as well as the DLLs in the tool's own runtime directory. This allows the `MetadataLoadContext` to correctly resolve and inspect both modern .NET and older .NET Framework assemblies and their references.
    -   **Pass 2 (Analysis):** It then iterates through each indexed assembly. For each one, it determines all versions of the target DLL that are reachable through its dependency graph. This is done by calling an iterative, stack-based, depth-first search helper function (`FindDependenciesIterative`) for each of its direct dependencies.
    -   The analysis is optimized with a **memoization cache** to store the results for already-computed sub-graphs, avoiding redundant work. The iterative traversal is immune to `StackOverflowException` errors caused by deep or circular dependency graphs.
-   `ConsoleLogger`: The concrete implementation of `ILogger`. It writes formatted and color-coded messages to the standard console output.
-   `CsvResultWriter`: The concrete implementation of `IResultWriter`. It takes the scan results and formats them into a CSV file, now including the `ReferenceType` column.

## 3. Data Models

-   `ScanResult`: A class that aggregates the results of a scan. It includes statistics and a list of `ReferenceMatch` objects.
-   `ReferenceMatch`: Represents a single found dependency. It stores the path of the source assembly and the name, version, and **type ("Direct" or "Indirect")** of the reference.
-   `AssemblyDetails`: A helper class used during the indexing phase. It holds the essential metadata for a single assembly: its name, file path, the `Assembly` object loaded into the `MetadataLoadContext`, and a list of its direct `AssemblyName` references.
-   `AssemblyNameComparer`: A custom `IEqualityComparer` used to ensure that `AssemblyName` objects are treated as unique based on their full name (including version, culture, etc.), which is critical for correctly identifying multiple distinct versions of the same library.

## 4. Workflow

1.  **Initialization:** The `Main` method in `Program.cs` is invoked.
2.  **Argument Parsing:** Command-line arguments are parsed and validated.
3.  **Component Instantiation:** A `ConsoleLogger` and `AssemblyReferenceScanner` are created.
4.  **Scanning (via `scanner.Scan()`):**
    a.  **Indexing Pass:** The scanner creates a `PathAssemblyResolver` seeded with all DLLs in the target directory and the tool's runtime directory. It uses this resolver to create a `MetadataLoadContext`. It then enumerates all `.dll`/`.exe` files, loading each into the context. Essential metadata for each is stored in a dictionary, mapping the assembly's simple name to its details. This builds a complete, cross-runtime dependency graph.
    b.  **Analysis Pass:** The scanner iterates through each assembly in the indexed graph. For each assembly:
        i.  It checks for **direct references** to the target DLL and adds them to the results.
        ii. It then begins a traversal for **indirect references**. For each of its direct dependencies, it calls an iterative helper function (`FindDependenciesIterative`).
        iii. The helper function performs a stack-based, depth-first search, using a memoization cache to return pre-computed results instantly. It is protected against circular references.
        iv. Any unique indirect references found are added to the results.
5.  **Console Reporting:** After the scan completes, the `ScanResult` is formatted and printed to the console, now showing the reference type.
6.  **CSV Export (Optional):** If a `csvOutputPath` was provided, the `CsvResultWriter` is used to save the results to a file, including the new `ReferenceType` column.
7.  **Termination:** The application exits with an appropriate exit code.

### Workflow Diagram

```mermaid
graph TD
    A[Start] --> B{Input: Directory Path & Target DLL};
    B --> C[PASS 1: Indexing];
    subgraph PASS 1: Indexing
        C --> D{For each *.dll/*.exe file};
        D --> E{Is it a valid .NET Assembly?};
        E -- Yes --> F[Load with MetadataLoadContext];
        F --> G[Store AssemblyDetails in a Dictionary];
        G --> D;
        E -- No --> D;
        D -- All files processed --> H[Dependency Graph Created];
    end

    H --> I[PASS 2: Analysis];
    subgraph PASS 2: Analysis
        I --> J{For each Assembly in the graph};
        J --> K{Check for Direct Reference to Target};
        K -- Found --> L[Add to Results as 'Direct'];

        K -- Not Found / Continue --> M{For each dependency of the Assembly};
        M --> N[Scan for Indirect References];
        subgraph Scan for Indirect References
            N --> O[Iterative DFS using a Stack];
            O --> P{Use Memoization Cache?};
            P -- Yes --> Q[Return cached result];
            P -- No --> R[Traverse graph];
            R --> S{Cycle Detected?};
            S -- Yes --> T[Stop this path];
            S -- No --> R;
            R -- Target Found --> U[Collect Versions];
        end
        U --> V[Add to Results as 'Indirect'];
        V --> J;
        L --> J;
        M -- All dependencies checked --> J;
        J -- All assemblies analyzed --> W[Analysis Complete];
    end
    
    W --> X{Generate Output};
    X --> Y[Print to Console];
    X --> Z[Write to CSV File];
```
