# Object snapshot regressions

Run `dotnet run --project Tests/ObjectSnapshots/ObjectSnapshots.csproj` from the repository root.

This executable compiles the production capture, placement, clearing, batch,
position-index and snapshot-context sources against a small in-memory Eco API
fixture. It needs no game server or test framework packages. Assertions exercise
spatial snapshot reversal, overlapping objects, hierarchy, failure recovery,
container contents and one manager enumeration per operation.

The fixture models `Destroy()` returning the pre-destruction state, and parent
destruction detaching children, as in the inspected Eco source. It does not
validate the actual game's networking, physics, persistence or component state.
Live server checks remain necessary for those boundaries.
