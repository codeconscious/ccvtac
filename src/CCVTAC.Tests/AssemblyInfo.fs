module AssemblyInfo

open Xunit

// Assembly-level test configuration for CCVTAC.Tests.
// Disables xUnit test parallelization because Printer writes to the global
// AnsiConsole, and the tests swap that console to capture output. Running
// tests in parallel would let one test capture another test's output.
[<assembly: CollectionBehavior(DisableTestParallelization = true)>]
do ()
