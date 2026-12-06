using System.Runtime.CompilerServices;

// The benchmark harness drives the upstream iteration cores (Procedures.IterIsmcts / IterMoismcts) directly and reads
// the nodes they build, so it needs the node types the public API keeps internal. Scoped to that one project on purpose.
[assembly: InternalsVisibleTo("Ismcts.Bench")]

// The test project checks the internal building blocks as well as the public search surface: UCT selection, the node
// statistics, the iteration procedures and the budget split. Scoped to that one project on purpose.
[assembly: InternalsVisibleTo("Ismcts.Tests")]
