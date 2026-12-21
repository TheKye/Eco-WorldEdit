using System.Numerics;
using Eco.Gameplay.Components.Storage;
using Eco.Gameplay.Objects;
using Eco.Mods.WorldEdit;
using Eco.Mods.WorldEdit.Core;
using Eco.Mods.WorldEdit.Core.Commands;
using Eco.Mods.WorldEdit.Core.Managers;
using Eco.Mods.WorldEdit.Model;
using Eco.Mods.WorldEdit.Model.BlockData;
using Eco.Mods.WorldEdit.Model.Components;
using Eco.Shared.IoC;
using Eco.Shared.Math;
using Eco.World.Blocks;
using Eco.World.Color;
using World = Eco.World.World;

var tests = new (string Name, Action Run)[]
{
	("lift paste / undo / redo / undo", () =>
	{
		var changes = Paste(Object(typeof(LiftObject), new(10, 20, 10)));
		Check(Live().Length == 1, "lift was not created");
		for (int i = 0; i < 3; i++)
		{
			var redo = Reverse(changes);
			Check(Live().Length == 0, "undo left the lift alive");
			changes = Reverse(redo);
			Check(Live().Length == 1, "redo lost or duplicated the lift");
		}
		Reverse(changes);
		Check(Live().Length == 0, "final undo failed");
	}),
	("zero and null occupancy preserve underlying block", () =>
	{
		foreach (Type type in new[] { typeof(NoFootprintObject), typeof(NullFootprintObject) })
		{
			World.SetBlock(typeof(StoneBlock), new(10, 20, 10));
			var changes = Paste(Object(type, new(10, 20, 10)));
			Check(World.GetBlock(new(10, 20, 10)) is StoneBlock, "placement erased independent terrain");
			Check(changes.AffectedBlocks.Any(b => b.BlockType == typeof(StoneBlock)), "anchor before-image is missing");
			var redo = Reverse(changes);
			Check(Live().Length == 0 && World.GetBlock(new(10, 20, 10)) is StoneBlock, "undo did not restore object absence and terrain");
			var undo = Reverse(redo);
			Check(Live().Length == 1 && World.GetBlock(new(10, 20, 10)) is StoneBlock, "redo did not preserve terrain");
			Reverse(undo);
		}
	}),
	("overlapping blockless objects survive restoration", () =>
	{
		var changes = Paste(Object(typeof(LiftObject), new(10, 20, 10)), Object(typeof(NoFootprintObject), new(10, 20, 10)));
		Check(Live().Length == 2, "later placement erased an already restored object");
		var redo = Reverse(changes);
		Check(Live().Length == 0, "undo left one overlapping object");
		Reverse(redo);
		Check(Live().Length == 2, "redo duplicated or lost overlapping objects");
	}),
	("ordinary occupancy blocks also protect restored siblings", () =>
	{
		var changes = Paste(Object(typeof(WorldObject), new(10, 20, 10)), Object(typeof(WorldObject), new(10, 20, 10)));
		Check(Live().Length == 2, "ordinary restored sibling was destroyed");
		var redo = Reverse(changes);
		Check(Live().Length == 0, "undo left an overlapping ordinary object");
		Reverse(redo);
		Check(Live().Length == 2, "redo lost ordinary siblings");
	}),
	("capture deduplicates object and retains independent cells", () =>
	{
		Create(typeof(LiftObject), new(10, 20, 10));
		World.SetBlock(typeof(StoneBlock), new(11, 20, 10));
		var manager = Manager(out _);
		var context = new BlockCaptureContext();
		var captured = manager.Capture(new(10, 20, 10), Vector3.Zero, context);
		captured.AddRange(manager.Capture(new(11, 20, 10), Vector3.Zero, context));
		Check(captured.Count(b => b.IsWorldObjectInternally()) == 1, "object captured more than once");
		Check(captured.Count(b => b.IsBlockInternally()) == 2 && captured.Any(b => b.BlockType == typeof(StoneBlock)), "independent cells were lost");
	}),
	("batch delete and reverse restore blockless object", () =>
	{
		Create(typeof(LiftObject), new(10, 20, 10));
		var manager = Manager(out var changes);
		manager.TryScheduleBlock(typeof(EmptyBlock), new(11, 20, 10));
		manager.CommitBatch();
		Check(Live().Length == 0, "direct batch replacement bypassed removal");
		Reverse(changes);
		Check(Live().Length == 1, "delete undo failed");
	}),
	("immediate replacement clears object and restores terrain", () =>
	{
		Create(typeof(LiftObject), new(10, 20, 10));
		World.SetBlock(typeof(StoneBlock), new(10, 20, 10));
		var manager = Manager(out var changes);
		manager.TrySetBlock(typeof(EmptyBlock), new(10, 20, 10));
		Check(Live().Length == 0, "immediate removal failed");
		Reverse(changes);
		Check(Live().Length == 1 && World.GetBlock(new(10, 20, 10)) is StoneBlock, "undo lost terrain or object");
	}),
	("container contents are not duplicated as terrain snapshots", () =>
	{
		var stockpile = Create(typeof(WorldObject), new(10, 20, 10));
		stockpile.Components[typeof(WorldStockpileComponent)] = new WorldStockpileComponent();
		foreach (var cell in stockpile.WorldOccupancy) World.SetBlock(typeof(CrateBlock), cell);
		var manager = Manager(out _);
		var context = new BlockCaptureContext();
		var captured = manager.Capture(new(10, 20, 10), Vector3.Zero, context);
		captured.AddRange(manager.Capture(new(11, 20, 10), Vector3.Zero, context));
		Check(captured.Count == 1 && captured[0].IsWorldObjectInternally(), "inventory contents leaked into ordinary block snapshot");
		manager.TryScheduleBlock(typeof(EmptyBlock), new(10, 20, 10));
		manager.CommitBatch();
		Check(stockpile.IsDestroyed, "container fallback failed to remove owner");
	}),
	("partial selection preserves terrain under entire object", () =>
	{
		Create(typeof(LiftObject), new(10, 20, 10));
		World.SetBlock(typeof(StoneBlock), new(11, 20, 10));
		var manager = Manager(out var changes);
		manager.TryScheduleBlock(typeof(EmptyBlock), new(10, 20, 10));
		manager.CommitBatch();
		Check(changes.AffectedBlocks.Any(b => b.LocalPosition == new Vector3(11, 20, 10) && b.BlockType == typeof(StoneBlock)), "uncaptured part of object's terrain missing");
		var redo = Reverse(changes);
		Check(Live().Length == 1 && World.GetBlock(new(11, 20, 10)) is StoneBlock, "undo erased terrain outside selected cell");
		Reverse(redo);
		Check(Live().Length == 0 && World.GetBlock(new(11, 20, 10)) is StoneBlock, "redo lost independent terrain");
	}),
	("move sequence reverses source and destination together", () =>
	{
		Create(typeof(LiftObject), new(10, 20, 10));
		World.SetBlock(typeof(StoneBlock), new(11, 20, 10));
		var manager = Manager(out var changes);
		var context = new BlockCaptureContext();
		var snapshot = manager.Capture(new(10, 20, 10), Vector3.Zero, context);
		manager.TryScheduleBlock(typeof(EmptyBlock), new(10, 20, 10));
		manager.TryScheduleBlock(typeof(EmptyBlock), new(11, 20, 10));
		manager.CommitBatch();
		manager.Restore(snapshot, new Vector3(30, 0, 0), default);
		Check(Live().Single().Position == new Vector3(40, 20, 10) && World.GetBlock(new(41, 20, 10)) is StoneBlock, "move lost object or terrain");
		var redo = Reverse(changes);
		Check(Live().Single().Position == new Vector3(10, 20, 10) && World.GetBlock(new(11, 20, 10)) is StoneBlock && World.GetBlock(new(41, 20, 10)) is EmptyBlock, "move undo lost source or destination state");
		Reverse(redo);
		Check(Live().Single().Position == new Vector3(40, 20, 10), "move redo duplicated object");
	}),
	("hierarchy capture / delete / undo keeps local parent links", () =>
	{
		var parent = Create(typeof(WorldObject), new(10, 20, 10));
		Create(typeof(LiftObject), new(13, 20, 10), parent);
		var manager = Manager(out var changes);
		manager.TryScheduleBlock(typeof(EmptyBlock), new(10, 20, 10));
		manager.CommitBatch();
		Check(Live().Length == 0, "parent removal detached and left child alive");
		var captured = changes.AffectedBlocks.Select(b => b.BlockData).OfType<WorldObjectBlockData>().ToArray();
		Check(captured.Length == 2 && captured.Single(d => d.ParentId is not null).ParentId == captured.Single(d => d.ParentId is null).ObjectId, "local hierarchy identifiers changed");
		var redo = Reverse(changes);
		Check(Live().Length == 2 && Live().Single(o => o.AttachedTo.IsSet).AttachedTo.Object == Live().Single(o => !o.AttachedTo.IsSet), "undo did not reattach child");
		Reverse(redo);
		Check(Live().Length == 0, "redo left hierarchy member alive");
	}),
	("creation failure keeps spatial undo snapshot", () =>
	{
		WorldObjectManager.FailOnCreate = 2;
		var manager = Manager(out var changes);
		ExpectFailure(() => manager.Restore([], [], [Object(typeof(LiftObject), new(10, 20, 10)), Object(typeof(LiftObject), new(30, 20, 10))], Vector3.Zero, false, default));
		Check(Live().Length == 1 && changes.ChangedBlocks > 0, "partial creation was not recorded");
		Reverse(changes);
		Check(Live().Length == 0, "undo left partially created object");
	}),
	("attached object without placed blocks preserves its terrain", () =>
	{
		var parent = Create(typeof(WorldObject), new(10, 20, 10));
		Create(typeof(WorldObject), new(13, 20, 10), parent);
		World.SetBlock(typeof(StoneBlock), new(14, 20, 10));
		var manager = Manager(out var changes);
		manager.TryScheduleBlock(typeof(EmptyBlock), new(10, 20, 10));
		manager.CommitBatch();
		Reverse(changes);
		Check(Live().Length == 2 && World.GetBlock(new(14, 20, 10)) is StoneBlock, "child restoration erased its independent terrain");
	}),
	("component failure after ForceAdd remains reversible", () =>
	{
		WorldObjectManager.FailStorage = true;
		var data = (WorldObjectBlockData)Object(typeof(StorageObject), new(10, 20, 10)).BlockData!;
		var block = new WorldEditBlock(typeof(WorldObjectBlock), new(10, 20, 10), data with { Components = [new StorageComponentData([new(typeof(Eco.Gameplay.Items.Item), 1)])] }, null);
		var manager = Manager(out var changes);
		ExpectFailure(() => manager.Restore([], [], [block], Vector3.Zero, false, default));
		Check(changes.ChangedBlocks > 0, "component failure lost mutation record");
		Reverse(changes);
		Check(Live().Length == 0, "undo left component-failed object");
	}),
	("cancellation after creation remains reversible", () =>
	{
		using var cancel = new CancellationTokenSource();
		WorldObjectManager.AfterCreate = cancel.Cancel;
		var manager = Manager(out var changes);
		ExpectFailure(() => manager.Restore([], [], [Object(typeof(LiftObject), new(10, 20, 10))], Vector3.Zero, false, cancel.Token));
		WorldObjectManager.AfterCreate = null;
		Check(changes.ChangedBlocks > 0, "cancelled creation lost mutation record");
		Reverse(changes);
		Check(Live().Length == 0, "undo left cancelled object");
	}),
	("exception after destruction preserves recovery snapshot", () =>
	{
		var obj = Create(typeof(LiftObject), new(10, 20, 10));
		obj.ThrowAfterDestroy = true;
		var manager = Manager(out var changes);
		manager.TryScheduleBlock(typeof(EmptyBlock), new(10, 20, 10));
		ExpectFailure(() => manager.CommitBatch());
		Check(obj.IsDestroyed && changes.ChangedBlocks > 0, "partial removal lost mutation record");
		Reverse(changes);
		Check(Live().Length == 1, "removal recovery lost object");
	}),
	("index updates during operation without repeated global scans", () =>
	{
		var manager = Manager(out var changes);
		manager.Capture(new(10, 20, 10), Vector3.Zero, new());
		manager.Restore([], [], [Object(typeof(NoFootprintObject), new(10, 20, 10))], Vector3.Zero, false, default);
		manager.Restore([], [], [Object(typeof(NoFootprintObject), new(10, 20, 10))], Vector3.Zero, false, default);
		Check(Live().Length == 1, "index missed object created earlier in operation");
		for (int i = 0; i < 2000; i++) manager.Capture(new(i % 100, 20, i / 100), Vector3.Zero, new());
		Check(FixtureManager.Instance.Enumerations == 1, "global manager rescanned for every cell");
		Check(changes.AffectedBlocks.All(b => !b.IsWorldObjectInternally()), "operation's own created objects leaked into before-image");
		Reverse(changes);
		Check(Live().Length == 0, "replacement within operation broke undo");
	}),
	("undo recovery leaves original independent snapshot reusable", () =>
	{
		var original = Paste(Object(typeof(LiftObject), new(10, 20, 10)), Object(typeof(LiftObject), new(30, 20, 10)));
		var originalEntries = original.AffectedBlocks.ToArray();
		Live()[0].ThrowAfterDestroy = true;
		var manager = Manager(out var partialUndo);
		ExpectFailure(() => manager.Restore(original.AffectedBlocks, Vector3.Zero, default));
		Reverse(partialUndo);
		Check(Live().Length == 2, "recovery did not restore state before failed undo");
		Check(originalEntries.SequenceEqual(original.AffectedBlocks), "recovery mutated original snapshot");
		Reverse(original);
		Check(Live().Length == 0, "original snapshot could not undo recreated instances");
	}),
	("redo recovery allows retry without server identity bindings", () =>
	{
		var redo = Reverse(Paste(Object(typeof(LiftObject), new(10, 20, 10)), Object(typeof(LiftObject), new(30, 20, 10))));
		var originalEntries = redo.AffectedBlocks.ToArray();
		WorldObjectManager.FailOnCreate = WorldObjectManager.Creates + 2;
		var manager = Manager(out var partialRedo);
		ExpectFailure(() => manager.Restore(redo.AffectedBlocks, Vector3.Zero, default));
		Reverse(partialRedo);
		Check(Live().Length == 0, "recovery did not remove partially recreated object");
		WorldObjectManager.FailOnCreate = 0;
		Check(originalEntries.SequenceEqual(redo.AffectedBlocks), "recovery mutated redo snapshot");
		Reverse(redo);
		Check(Live().Length == 2, "retry lost or duplicated recreated objects");
	}),
	("painting leaves live object intact", () =>
	{
		var obj = Create(typeof(LiftObject), new(10, 20, 10));
		Manager(out _).TrySetColor(new(10, 20, 10), new("FF0000"));
		Check(!obj.IsDestroyed && Live().Length == 1, "painting recreated or removed object");
	}),
	("world wrapping and live footprint recheck", () =>
	{
		var obj = Create(typeof(NoFootprintObject), new(-1, 20, 10));
		var index = new WorldObjectPositionIndex(FixtureManager.Instance.All, default);
		Check(index.Find(new(99, 20, 10), default).Single() == obj, "wrapped position mismatch");
		obj.Position = new(30, 20, 10);
		Check(!index.Find(new(99, 20, 10), default).Any(), "stale candidate matched old cell");
		index.Add(obj, default);
		Check(index.Find(new(30, 20, 10), default).Single() == obj, "index refresh failed");
	}),
	("highlighting object remains excluded", () =>
	{
		var obj = Create(typeof(WorldEditHighlightingObject), new(10, 20, 10));
		var manager = Manager(out var changes);
		manager.TryScheduleBlock(typeof(EmptyBlock), new(10, 20, 10));
		manager.CommitBatch();
		Check(!obj.IsDestroyed && !changes.AffectedBlocks.Any(b => b.IsWorldObjectInternally()), "highlight entered snapshot or was destroyed");
	})
};

int passed = 0;
foreach (var test in tests)
{
	Reset();
	try { test.Run(); passed++; Console.WriteLine($"PASS {test.Name}"); }
	catch (Exception error) { Console.Error.WriteLine($"FAIL {test.Name}: {error}"); Environment.ExitCode = 1; }
}
Console.WriteLine($"{passed}/{tests.Length} passed");

static void Reset()
{
	World.Blocks.Clear();
	BlockColorManager.Obj.Colors.Clear();
	FixtureManager.Instance.Objects.Clear(); FixtureManager.Instance.Enumerations = 0;
	ServiceHolder<IWorldObjectManager>.Obj = FixtureManager.Instance;
	WorldObjectManager.Creates = 0; WorldObjectManager.FailOnCreate = 0; WorldObjectManager.FailStorage = false; WorldObjectManager.AfterCreate = null;
	StrangeItemProtection.RemovedItems = 0;
}
static void Check(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
static void ExpectFailure(Action run) { bool failed = false; try { run(); } catch (InvalidOperationException) { failed = true; } catch (OperationCanceledException) { failed = true; } Check(failed, "expected fixture failure"); }
static WorldObject[] Live() => FixtureManager.Instance.Objects.Where(o => !o.IsDestroyed).ToArray();
static BlockManager Manager(out CommandChangeSet changes) { changes = new(); return new(new UserSession(), changes); }
static WorldObject Create(Type type, Vector3 position, WorldObject? parent = null) => WorldObjectManager.ForceAdd(type, new(), position, default, true, parent)!;
static WorldEditBlock Object(Type type, Vector3 position) => new(typeof(WorldObjectBlock), position, new WorldObjectBlockData(type, default, Guid.NewGuid(), null, "", []), null);
static CommandChangeSet Paste(params WorldEditBlock[] objects) { var manager = Manager(out var changes); manager.Restore([], [], objects, Vector3.Zero, false, default); return changes; }
static CommandChangeSet Reverse(CommandChangeSet snapshot) { var manager = Manager(out var changes); manager.Restore(snapshot.AffectedBlocks, Vector3.Zero, default); return changes; }
