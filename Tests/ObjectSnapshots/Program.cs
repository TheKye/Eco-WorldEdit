using System.Numerics;
using Eco.Gameplay.Components.Storage;
using Eco.Gameplay.Objects;
using Eco.Gameplay.Painting;
using Eco.Mods.TechTree;
using Eco.Mods.WorldEdit;
using Eco.Mods.WorldEdit.Core;
using Eco.Mods.WorldEdit.Core.Commands;
using Eco.Mods.WorldEdit.Core.Managers;
using Eco.Mods.WorldEdit.Core.Transformers;
using Eco.Mods.WorldEdit.Model;
using Eco.Mods.WorldEdit.Model.BlockData;
using Eco.Mods.WorldEdit.Model.Components;
using Eco.Mods.WorldEdit.Serializer.Converters;
using Eco.Mods.WorldEdit.Serializer.Migrations;
using Eco.Mods.WorldEdit.Utils.Eco;
using Eco.Mods.WorldEdit.Utils.Exceptions;
using Eco.Shared.IoC;
using Eco.Shared.Math;
using Eco.Shared.Painting;
using Eco.Shared.Utils;
using Eco.World.Blocks;
using Eco.World.Color;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using World = Eco.World.World;

var tests = new (string Name, Action Run)[]
{
	("clipboard rotation preserves player-relative placement and corner-relative geometry", () =>
	{
		var blocks = new List<WorldEditBlock> { new(typeof(StoneBlock), new Vector3(3, 0, 1), null, null) };
		var author = AuthorInformation.Unowned();
		var source = Clipboard.Create(blocks, [], [], author, new Vector3i(4, 1, 2), new Vector3i(-2, 1, 4));
		var cornerSource = Clipboard.Create(blocks, [], [], author, source.Dimension, null);
		Vector3[] relativePositions = [new(-3, -1, -5), new(-5, -1, 3), new(3, -1, 5), new(5, -1, -3)];

		foreach (Vector3 expectedPosition in relativePositions)
		{
			source = ClipboardTransformer.Rotate(source, 90);
			cornerSource = ClipboardTransformer.Rotate(cornerSource, 90);
			Check(source.Pivot.HasValue, "rotate dropped the player pivot");
			Check(source.Blocks.Single().LocalPosition - (Vector3)source.Pivot.GetValueOrDefault() == expectedPosition, "rotate moved the block relative to the player pivot");
			Check(source.Blocks.Single().LocalPosition == cornerSource.Blocks.Single().LocalPosition && source.Dimension == cornerSource.Dimension, "pivot changed the anchor geometry");
			Check(cornerSource.Pivot is null, "corner-relative rotation invented a pivot");
		}
	}),
	("clipboard normalization carries the pivot when an object extends the bounds", () =>
	{
		var source = Clipboard.Create([], [], [Object(typeof(NoFootprintObject), new(-0.25f, -1.5f, 0))], AuthorInformation.Unowned(), new Vector3i(2, 2, 2), new Vector3i(3, 1, -2));
		var normalized = ClipboardTransformer.Normalize(source);
		Check(normalized.Pivot == new Vector3i(4, 3, -2), "normalization did not move the pivot with the origin");
		Check(normalized.WorldObjects.Single().LocalPosition == new Vector3(0.75f, 0.5f, 0), "object placement was not normalized");
	}),
	("blueprints round-trip an optional clipboard pivot", () =>
	{
		var serializer = JsonSerializer.Create(new JsonSerializerSettings { Converters = { new JsonVector3iConverter() } });
		foreach (Vector3i? pivot in new Vector3i?[] { new(-4, 2, 7), Vector3i.Zero, null })
		{
			var source = Clipboard.Create([], [], [], AuthorInformation.Unowned(), new Vector3i(1, 1, 2), pivot);
			var json = JObject.FromObject(source.ToBlueprint(), serializer);
			Check(pivot.HasValue ? json["Pivot"] is JArray { Count: 3 } : json.Property("Pivot") is null, "blueprint did not encode its optional pivot as expected");
			var imported = Clipboard.Create(json.ToObject<EcoBlueprint>(serializer)!);
			Check(imported.Pivot == pivot && imported.Dimension == source.Dimension, "blueprint serialization lost the pivot or dimensions");
		}
	}),
	("legacy blueprint normalization recovers the v2 pivot only", () =>
	{
		foreach (Version originalVersion in new[] { new Version(1, 3), new Version(1, 4) })
		{
			var block = new JObject { ["Position"] = new JArray(5, -1, 2) };
			var root = LegacyBlueprint(block);
			root["Version"] = "1.4";
			root["Dimension"] = new JArray(1, 1, 1);
			var info = new MigrationInfo(originalVersion, new Version(0, 14, 0));
			new BlueprintMigrationTo1_5().Migrate(root, info);
			new BlueprintMigrationTo1_6().Migrate(root, info);
			Check(JToken.DeepEquals(block["Position"], new JArray(0f, 0f, 0f)), "legacy coordinates were not normalized");
			Check(originalVersion.Minor == 3 ? JToken.DeepEquals(root["Pivot"], new JArray(-5, 1, -2)) : root.Property("Pivot") is null, "migration changed the expected placement mode");
		}
	}),
	("blueprint 1.6 migrates whole-block color to six solid layers", () =>
	{
		var painted = LegacyBlock(typeof(StoneBlock), "#10203080");
		var transparent = LegacyBlock(typeof(StoneBlock), "#10203000");
		var unpainted = LegacyBlock(typeof(StoneBlock), null);
		var root = LegacyBlueprint(painted, transparent, unpainted);

		new BlueprintMigrationTo1_6().Migrate(root, LegacyMigrationInfo());

		Check((string?)root["Version"] == "1.6", "blueprint format did not advance");
		Check(new[] { painted, transparent, unpainted }.All(block => block.Property("Color") is null), "legacy Color survived migration");
		var paint = ReadPaint(painted);
		Check(paint.Select(layer => layer.Face).SequenceEqual(PaintFaceExtensions.All), "solid coat did not cover all six faces");
		Check(paint.All(layer => layer.Slot == 0 && layer.Pattern == "Solid" && layer.Rotation == 0 && layer.Color == "#10203080"), "solid coat lost its color or alpha");
		Check(ReadPaint(transparent).Count == 0 && ReadPaint(unpainted).Count == 0, "transparent or absent color created paint");
	}),
	("old road types reuse Eco replacement, top pattern and rotation", () =>
	{
		var ramp = LegacyBlock(typeof(AsphaltConcreteWhiteRampDashLineA90Block), "#102030");
		var cube = LegacyBlock(typeof(AsphaltConcreteWhiteCubeBlock), null);
		var edge = LegacyBlock(typeof(AsphaltConcreteWhiteEdgeBlock), null);
		var sameAsTop = LegacyBlock(typeof(AsphaltConcreteWhiteCubeBlock), "#FFFFFFFF");
		var root = LegacyBlueprint(ramp, cube, edge, sameAsTop);

		new BlueprintMigrationTo1_6().Migrate(root, LegacyMigrationInfo());
		new BlueprintRoadMarkingMigration().Migrate(root, LegacyMigrationInfo());

		Check((string?)ramp["BlockType"] == typeof(AsphaltConcreteRampA90Block).AssemblyQualifiedName, "ramp form or rotation was replaced incorrectly");
		Check(ReadPaint(ramp).Count == 7 && ReadPaint(ramp).Last() == new BlockPaintLayer(PaintFace.Top, 1, "DashedLine", 2, "#FFFFFFFF"), "road pattern did not stack above the old color");
		Check((string?)cube["BlockType"] == typeof(AsphaltConcreteCubeBlock).AssemblyQualifiedName && ReadPaint(cube).Single() == new BlockPaintLayer(PaintFace.Top, 0, "Solid", 0, "#FFFFFFFF"), "white cube did not get top-only solid paint");
		Check((string?)edge["BlockType"] == typeof(AsphaltConcreteCubeBlock).AssemblyQualifiedName && ReadPaint(edge).Count == 0, "neighbor-dependent edge got a pattern");
		Check(ReadPaint(sameAsTop).Count == 6, "identical top paint was stacked twice");
	}),
	("face paint survives capture, JSON, paste, undo and redo across pattern IDs", () =>
	{
		Vector3i source = new(10, 20, 10);
		Vector3i destination = new(20, 20, 20);
		World.SetBlock(typeof(StoneBlock), source);
		World.SetBlock(typeof(StoneBlock), destination);
		var blockPaint = new BlockPaintLayers();
		blockPaint[PaintFace.Top, 0] = new(0, 0, ByteColor.FromHex("#102030FF"));
		blockPaint[PaintFace.Top, 2] = new(7, 3, ByteColor.FromHex("#A0B0C080"));
		blockPaint[PaintFace.Left, 0] = new(11, 1, ByteColor.FromHex("#00FF00FF"));
		BlockColorManager.Obj.SetPaint(source, blockPaint);

		var clipboard = Manager(out _).Capture(source, (Vector3)source, new BlockCaptureContext()).Single();
		var imported = JObject.FromObject(clipboard).ToObject<WorldEditBlock>()!;
		PaintPatternManager.Patterns = [(50, new("CenterLine")), (51, new("DashedLine"))];
		Manager(out var changes).Restore([imported], (Vector3)destination, default);
		var pasted = BlockColorManager.Obj.GetPaint(destination);
		Check(pasted[PaintFace.Top, 0] == blockPaint[PaintFace.Top, 0] && pasted[PaintFace.Top, 1].IsEmpty, "palette or empty slot changed");
		Check(pasted[PaintFace.Top, 2] == new PaintLayer(50, 3, ByteColor.FromHex("#A0B0C080")) && pasted[PaintFace.Left, 0].Pattern == 51, "patterns were not remapped by name");

		var redo = Reverse(changes);
		Check(World.GetBlock(destination) is StoneBlock && !BlockColorManager.Obj.IsPainted(destination), "undo left paint on the same block type");
		Reverse(redo);
		Check(BlockPaint.Capture(BlockColorManager.Obj.GetPaint(destination)).SequenceEqual(imported.Paint!), "redo lost face paint");
	}),
	("clipboard yaw rotates patterns with the rendered face axes", () =>
	{
		BlockPaintLayer[] paint =
		[
			new(PaintFace.Front, 0, "CenterLine", 1, "#FFFFFFFF"),
			new(PaintFace.Top, 1, "CenterLine", 3, "#FFFFFFFF"),
			new(PaintFace.Bottom, 0, "CenterLine", 0, "#FFFFFFFF"),
			new(PaintFace.Top, 0, "Solid", 0, "#FFFFFFFF")
		];
		var rotated = BlockPaint.Rotate(paint, 1)!;
		Check(rotated[0] == (paint[0] with { Face = PaintFace.Right }), "side face yaw was incorrect");
		Check(rotated[1].Rotation == 0 && rotated[2].Rotation == 3 && rotated[3] == paint[3], "top or bottom pattern rotated incorrectly");
		Check(BlockPaint.Rotate(rotated, 3)!.SequenceEqual(paint), "inverse yaw did not recover paint");
	}),
	("unavailable paint pattern fails before placing a block", () =>
	{
		Vector3i destination = new(10, 20, 10);
		World.SetBlock(typeof(StoneBlock), destination);
		var before = World.GetBlock(destination);
		var block = new WorldEditBlock(typeof(StoneBlock), Vector3.Zero, null, [new(PaintFace.Top, 0, "Missing", 0, "#FFFFFFFF")]);
		try
		{
			Manager(out _).Restore([block], (Vector3)destination, default);
			throw new InvalidOperationException("unknown pattern was accepted");
		}
		catch (WorldEditCommandException)
		{
			Check(ReferenceEquals(World.GetBlock(destination), before) && !BlockColorManager.Obj.IsPainted(destination), "missing pattern changed destination");
		}
	}),
	("whole-block color replaces face layers and undo restores them", () =>
	{
		Vector3i position = new(10, 20, 10);
		World.SetBlock(typeof(StoneBlock), position);
		var original = new BlockPaintLayers();
		original[PaintFace.Top, 0] = new(7, 2, ByteColor.FromHex("#A0B0C0FF"));
		BlockColorManager.Obj.SetPaint(position, original);

		var manager = Manager(out var changes);
		Check(manager.TrySetColor(position, ByteColor.FromHex("#10203080")), "solid color could not be applied");
		var solid = BlockPaint.Capture(BlockColorManager.Obj.GetPaint(position));
		Check(solid.Count == 6 && solid.All(layer => layer.Pattern == "Solid" && layer.Color == "#10203080"), "solid color did not replace face layers");
		Reverse(changes);
		Check(BlockPaint.Capture(BlockColorManager.Obj.GetPaint(position)).SequenceEqual(BlockPaint.Capture(original)), "undo did not restore the decorated face");
		Check(Manager(out _).TrySetColor(position, ByteColor.FromHex("#10203000")) && !BlockColorManager.Obj.IsPainted(position), "clear color left face paint");
	}),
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
	BlockColorManager.Obj.Paints.Clear();
	PaintPatternManager.Patterns = [(7, new("CenterLine")), (11, new("DashedLine"))];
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
static JObject LegacyBlueprint(params JObject[] blocks) => new()
{
	["Version"] = "1.5",
	["Blocks"] = new JArray(blocks),
	["Plants"] = new JArray(),
	["Objects"] = new JArray()
};
static JObject LegacyBlock(Type type, string? color) => new() { ["BlockType"] = type.AssemblyQualifiedName, ["Color"] = color };
static MigrationInfo LegacyMigrationInfo() => new(new Version(1, 5), new Version(0, 14, 1, 1));
static IReadOnlyList<BlockPaintLayer> ReadPaint(JObject block) => block["Paint"]?.ToObject<BlockPaintLayer[]>() ?? [];
