using System.Runtime.CompilerServices;

// The test project asserts the exact Kuhn solver, the CFR baseline and the per-information-set harness against the
// library, so it needs the helpers those files keep internal. Scoped to that one project on purpose.
[assembly: InternalsVisibleTo("Ismcts.Tests")]
