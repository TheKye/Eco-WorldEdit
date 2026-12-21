// Minimal Eco API fixture; production BlockManager sources are linked by the project.
global using Eco.Mods.WorldEdit.Utils;
using System.Numerics;

namespace Eco.Shared.Math
{
	public readonly record struct Vector3i(int x, int y, int z)
	{
		public int Y => this.y;
		public static explicit operator Vector3i(Vector3 value) => new((int)value.X, (int)value.Y, (int)value.Z);
		public static implicit operator Vector3(Vector3i value) => new(value.x, value.y, value.z);
		public static Vector3i operator +(Vector3i a, Vector3i b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
	}
	public readonly record struct Quaternion;
	public static class VectorExtensions
	{
		public static Vector3i XYZi(this Vector3 value) => new((int)MathF.Round(value.X), (int)MathF.Round(value.Y), (int)MathF.Round(value.Z));
		public static Vector3i WorldPosition3iOrInvalid(this Vector3i value) => value;
	}
}
namespace Eco.Shared.IoC { public static class ServiceHolder<T> { public static T Obj = default!; } }
namespace Eco.Shared.Utils
{
	public static class Extensions
	{
		public static bool DerivesFrom<T>(this Type type) => typeof(T).IsAssignableFrom(type);
		public static T GetOr<TKey, T>(this Dictionary<TKey, T> values, TKey key, T fallback) where TKey : notnull => values.GetValueOrDefault(key, fallback);
		public static bool IsPaidItem(this Eco.Gameplay.Items.Item item) => false;
	}
}
namespace Eco.Core.Utils
{
	public sealed class Result
	{
		public bool Success { get; init; } = true;
		public bool Failed => !this.Success;
		public string Message { get; init; } = "";
		public static Result Succeeded => new();
	}
}
namespace Eco.Gameplay.Players { public class User; public class Player; }
namespace Eco.Gameplay.Blocks
{
	public class Impenetrable;
	public sealed class BlockContainerManager
	{
		public static readonly BlockContainerManager Obj = new();
		public bool IsBlockContained(Eco.Shared.Math.Vector3i position) => Eco.Gameplay.Objects.FixtureManager.Instance.Objects.Any(o => !o.IsDestroyed && o.HasComponent<Eco.Gameplay.Components.Storage.WorldStockpileComponent>() && o.WorldOccupancy.Contains(position));
	}
}
namespace Eco.Gameplay.Plants { public class PlantBlock : Eco.World.Blocks.Block; public class TreeBlock : PlantBlock; }
namespace Eco.Gameplay.Systems.EcoMarketplace { }
namespace Eco.World.Blocks
{
	public class Block { public bool Is<T>() => this is T; }
	public class EmptyBlock : Block;
	public class StoneBlock : Block;
	public class CrateBlock : Block;
	public interface IWaterBlock;
}
namespace Eco.World.Color
{
	public readonly record struct ByteColor(string HexRGBA)
	{
		public static ByteColor Clear => new("");
		public static ByteColor FromHex(string value) => new(value);
	}
	public class BlockColorManager
	{
		public static readonly BlockColorManager Obj = new();
		public Dictionary<Eco.Shared.Math.Vector3i, ByteColor> Colors = new();
		public bool TryGetColorData(Eco.Shared.Math.Vector3i position, out ByteColor color) => this.Colors.TryGetValue(position, out color);
		public void SetColor(Eco.Shared.Math.Vector3i position, ByteColor color) => this.Colors[position] = color;
		public void ClearColors(IEnumerable<Eco.Shared.Math.Vector3i> positions, bool sync) { foreach (var position in positions) this.Colors.Remove(position); }
	}
}
namespace Eco.World
{
	using Eco.Shared.Math;
	using Eco.World.Blocks;
	public readonly record struct BlockChange(Type BlockType, Vector3i Position);
	public static class World
	{
		public static readonly Dictionary<Vector3i, Block> Blocks = new();
		public static Vector3i GetWrappedWorldPosition(Vector3i p) => new((p.x % 100 + 100) % 100, p.y, (p.z % 100 + 100) % 100);
		public static Block GetBlock(Vector3i p) => Blocks.GetValueOrDefault(GetWrappedWorldPosition(p), new EmptyBlock());
		public static void SetBlock(Type type, Vector3i p) => Blocks[GetWrappedWorldPosition(p)] = (Block)Activator.CreateInstance(type)!;
		public static void DeleteBlock(Vector3i p, bool sync = true) => Blocks.Remove(GetWrappedWorldPosition(p));
		public static void BatchApply(IEnumerable<BlockChange> changes) { foreach (var change in changes) SetBlock(change.BlockType, change.Position); }
	}
}
namespace Eco.Gameplay.Occupancy
{
	using Eco.Shared.Math;
	public record BlockOccupancy(Vector3i Offset, Type? BlockType);
	public static class OccupancyUtils
	{
		public static Vector3i PickOriginCell(Type type, Vector3 position, Quaternion rotation, List<BlockOccupancy> occupancy) => position.XYZi();
		public static List<Vector3i> ToWorldPositions(Vector3i origin, IEnumerable<BlockOccupancy> occupancy, Quaternion rotation) => occupancy.Select(o => Eco.World.World.GetWrappedWorldPosition(origin + o.Offset)).ToList();
	}
}
namespace Eco.Gameplay.Items
{
	public class Item { public Type Type => this.GetType(); public static Item Get(Type type) => new(); }
	public class BlockItem : Item { public static BlockItem? FirstCreatingItem(Type type) => null; }
	public class WorldObjectItem : Item { public static Item GetCreatingItemTemplateFromType(Type type) => new(); }
}
namespace Eco.Gameplay.Objects
{
	using Eco.Shared.Math;
	using Eco.Gameplay.Occupancy;
	using Eco.World.Blocks;
	public interface IWorldObjectManager { IEnumerable<WorldObject> All { get; } }
	public sealed class FixtureManager : IWorldObjectManager
	{
		public static readonly FixtureManager Instance = new();
		public List<WorldObject> Objects = new();
		public int Enumerations;
		public IEnumerable<WorldObject> All { get { this.Enumerations++; return this.Objects.ToArray(); } }
	}
	public struct WorldObjectHandle
	{
		public WorldObject Object;
		public bool IsSet => this.Object is not null;
		public bool TryGetObject(out WorldObject? value) { value = this.Object; return value is not null; }
	}
	public class WorldObjectBlock : Block { public WorldObjectHandle WorldObjectHandle; }
	public class WorldObjectManyBlock : Block { public List<WorldObject> Objects = new(); }
	public class WorldObject
	{
		public Vector3 Position;
		public Quaternion Rotation;
		public string Name = "";
		public WorldObjectHandle AttachedTo;
		public List<WorldObject> Children = new();
		public bool IsDestroyed;
		public bool ThrowAfterDestroy;
		public Dictionary<Type, object> Components = new();
		public virtual bool PlacesBlocks => true;
		public Vector3i Position3i => this.Position.XYZi();
		public List<Vector3i> WorldOccupancy => OccupancyUtils.ToWorldPositions(this.Position3i, GetOccupancy(this.GetType()), this.Rotation);
		public static List<BlockOccupancy> GetOccupancy(Type type) => type == typeof(NoFootprintObject) ? new() : type == typeof(NullFootprintObject) ? new() { new(new(0, 0, 0), null) } : new() { new(new(0, 0, 0), typeof(WorldObjectBlock)), new(new(1, 0, 0), typeof(WorldObjectBlock)) };
		public bool HasComponent<T>() => this.Components.ContainsKey(typeof(T));
		public T? GetComponent<T>() where T : class => this.Components.GetValueOrDefault(typeof(T)) as T;
		public void SetName(string name) => this.Name = name;
		public bool Destroy()
		{
			bool wasDestroyed = this.IsDestroyed;
			if (wasDestroyed) return true;
			this.IsDestroyed = true;
			if (this.AttachedTo.Object is { } parent) parent.Children.Remove(this);
			foreach (var child in this.Children) child.AttachedTo = default;
			this.Children.Clear();
			foreach (var position in this.WorldOccupancy)
			{
				if (Eco.World.World.GetBlock(position) is WorldObjectBlock block && ReferenceEquals(block.WorldObjectHandle.Object, this)) Eco.World.World.DeleteBlock(position);
				if (Eco.World.World.GetBlock(position) is WorldObjectManyBlock many) { many.Objects.Remove(this); if (many.Objects.Count == 0) Eco.World.World.DeleteBlock(position); }
				if (this.HasComponent<Eco.Gameplay.Components.Storage.WorldStockpileComponent>()) Eco.World.World.DeleteBlock(position);
			}
			if (this.ThrowAfterDestroy) throw new InvalidOperationException("Fixture failure after removal");
			return wasDestroyed;
		}
	}
	public class LiftObject : WorldObject { public override bool PlacesBlocks => false; }
	public class NoFootprintObject : LiftObject;
	public class NullFootprintObject : LiftObject;
	public class StorageObject : LiftObject;
	public static class WorldObjectUtil
	{
		public static IEnumerable<WorldObject> AllAttachedRecursiveAndSelf(this WorldObject obj)
		{
			yield return obj;
			foreach (var child in obj.Children) foreach (var descendant in child.AllAttachedRecursiveAndSelf()) yield return descendant;
		}
	}
	public static class WorldObjectManager
	{
		public static int Creates;
		public static int FailOnCreate;
		public static bool FailStorage;
		public static Action? AfterCreate;
		public static WorldObject? ForceAdd(Type type, Eco.Gameplay.Players.User user, Vector3 position, Quaternion rotation, bool force, WorldObject? attachedToWorldObject)
		{
			if (++Creates == FailOnCreate) throw new InvalidOperationException("Fixture creation failure");
			var obj = (WorldObject)Activator.CreateInstance(type)!;
			obj.Position = position; obj.Rotation = rotation;
			if (attachedToWorldObject is not null) { obj.AttachedTo.Object = attachedToWorldObject; attachedToWorldObject.Children.Add(obj); }
			if (type == typeof(StorageObject)) obj.Components[typeof(Eco.Gameplay.Components.Storage.StorageComponent)] = new Eco.Gameplay.Components.Storage.StorageComponent { Inventory = new() { ThrowOnAdd = FailStorage } };
			FixtureManager.Instance.Objects.Add(obj);
			if (obj.PlacesBlocks && attachedToWorldObject is null)
				foreach (var cell in obj.WorldOccupancy)
				{
					if (Eco.World.World.GetBlock(cell) is WorldObjectBlock single)
						Eco.World.World.Blocks[cell] = new WorldObjectManyBlock { Objects = new() { single.WorldObjectHandle.Object, obj } };
					else if (Eco.World.World.GetBlock(cell) is WorldObjectManyBlock many) many.Objects.Add(obj);
					else if (Eco.World.World.GetBlock(cell) is not StoneBlock)
						Eco.World.World.Blocks[cell] = new WorldObjectBlock { WorldObjectHandle = new() { Object = obj } };
				}
			AfterCreate?.Invoke();
			return obj;
		}
	}
}
namespace Eco.Gameplay.Settlements.ClaimStakes.Internal { public class ClaimStakeObjectBase : Eco.Gameplay.Objects.WorldObject; }
namespace Eco.Gameplay.Components
{
	public class CustomTextComponent { public TextData TextData = new(); }
	public class TextData { public string Text = ""; }
	public class MintComponent { public object MintData = new(); public void InitializeCurrency(object currency) { } }
	public class PluginModulesComponent;
}
namespace Eco.Gameplay.Components.Storage
{
	public class WorldStockpileComponent;
	public class StorageComponent { public Inventory Inventory = new(); }
	public class Inventory
	{
		public bool ThrowOnAdd;
		public Eco.Core.Utils.Result TryAddItemsNonUnique(Type type, int quantity, Eco.Gameplay.Players.User user) => this.ThrowOnAdd ? throw new InvalidOperationException("Fixture component failure") : Eco.Core.Utils.Result.Succeeded;
	}
}
namespace Eco.Gameplay.Components.Store
{
	public class StoreComponent { public StoreData StoreData = new(); }
	public class StoreData { public List<object> BuyCategories = new(); public List<object> SellCategories = new(); }
}
namespace Eco.Simulation.Types { public class PlantSpecies { public string Name => this.GetType().Name; } }
namespace Eco.Simulation.Agents
{
	public enum DeathType { DivineIntervention }
	public class Plant
	{
		public Eco.Shared.Math.Vector3i Position;
		public Eco.Simulation.Types.PlantSpecies Species = new();
		public float YieldPercent, GrowthPercent;
		public bool Dead, Tended;
		public DeathType DeadType;
		public double DeathTime;
		public void Tick() { }
	}
}
namespace Eco.Simulation
{
	public static class EcoSim { public static readonly PlantSimulation PlantSim = new(); public static IEnumerable<object> AllSpecies => Array.Empty<object>(); }
	public class PlantSimulation
	{
		public Eco.Simulation.Agents.Plant? GetPlant(Eco.Shared.Math.Vector3i position) => null;
		public void DestroyPlant(Eco.Simulation.Agents.Plant plant, Eco.Simulation.Agents.DeathType type, bool sync) { }
		public Eco.Simulation.Agents.Plant SpawnPlant(Eco.Simulation.Types.PlantSpecies species, Eco.Shared.Math.Vector3i position, bool force) => new();
	}
}
namespace Eco.Mods.TechTree { public class DoorObject : Eco.Gameplay.Objects.WorldObject; }
namespace Eco.Mods.WorldEdit
{
	public class WorldEditHighlightingObject : Eco.Gameplay.Objects.LiftObject;
}
namespace Eco.Mods.WorldEdit.Core
{
	public class UserSession { public Eco.Gameplay.Players.User User = new(); public Eco.Gameplay.Players.Player Player = new(); }
}
namespace Eco.Mods.WorldEdit.Utils.Exceptions { public class WorldEditCommandException(string message) : Exception(message); }
namespace Eco.Mods.WorldEdit.Utils.Eco { public static class WorldHeight { public const int Min = 0; public const int Max = 200; public static bool IsValid(int y) => y >= Min && y <= Max; } }
namespace Eco.Mods.WorldEdit.Utils
{
	public static class Logging { public static void Warning(string message, global::Eco.Gameplay.Players.Player? player = null) { } public static void Error(string message, global::Eco.Gameplay.Players.Player? player = null) { } }
	public static class BlockUtils
	{
		public static bool IsPlantBlock(global::Eco.World.Blocks.Block block) => block is global::Eco.Gameplay.Plants.PlantBlock;
		public static bool TryGetBlockPosition(Vector3 value, out global::Eco.Shared.Math.Vector3i position) { position = (global::Eco.Shared.Math.Vector3i)value; return (Vector3)position == value; }
	}
}
namespace Eco.Mods.WorldEdit.Core.Managers
{
	public static class StrangeItemProtection
	{
		public static int RemovedItems;
		public static Eco.Core.Utils.Result CanCreateBlock(Eco.Gameplay.Players.User user, Type type, int amount = 1) => Eco.Core.Utils.Result.Succeeded;
		public static Eco.Core.Utils.Result CanCreateItem(Eco.Gameplay.Players.User user, Eco.Gameplay.Items.Item item, int amount = 1) => Eco.Core.Utils.Result.Succeeded;
		public static void IncrementUsedBlock(Eco.Gameplay.Players.User user, Type type) { }
		public static void IncrementUsedItem(Eco.Gameplay.Players.User user, Eco.Gameplay.Items.Item item, int amount = 1) { }
		public static void DecrementUsedItem(Eco.Gameplay.Players.User user, Eco.Gameplay.Items.Item item) => RemovedItems++;
		public static void DecrementUsed(Eco.Gameplay.Players.User user, Eco.World.Blocks.Block block) { }
	}
}
namespace Eco.Mods.WorldEdit.Model
{
	public record WorldEditBlock(Type BlockType, Vector3 LocalPosition, Eco.Mods.WorldEdit.Model.BlockData.IBlockData? BlockData, string? Color)
	{
		public bool IsWorldObjectInternally() => this.BlockData is Eco.Mods.WorldEdit.Model.BlockData.WorldObjectBlockData;
		public bool IsPlantInternally() => this.BlockData is Eco.Mods.WorldEdit.Model.BlockData.PlantBlockData;
		public bool IsBlockInternally() => this.BlockData is null;
		public bool IsSupportedInternally() => true;
		public bool IsEmptyBlock() => this.BlockType == typeof(Eco.World.Blocks.EmptyBlock) && this.BlockData is null;
	}
}
namespace Eco.Mods.WorldEdit.Model.BlockData
{
	public interface IBlockData;
	public record WorldObjectBlockData(Type WorldObjectType, Eco.Shared.Math.Quaternion Rotation, Guid? ObjectId, Guid? ParentId, string Name, IReadOnlyList<Eco.Mods.WorldEdit.Model.Components.IWorldObjectComponentData> Components) : IBlockData;
	public record PlantBlockData(Type PlantType, float YieldPercent, bool Dead, int DeadType, double DeathTime, float GrowthPercent, bool Tended) : IBlockData;
}
namespace Eco.Mods.WorldEdit.Model.Components
{
	public interface IWorldObjectComponentData;
	public record InventoryStackData(Type ItemType, int Quantity);
	public record StorageComponentData(IReadOnlyList<InventoryStackData> InventoryStacks) : IWorldObjectComponentData { public static StorageComponentData? Create(Eco.Gameplay.Components.Storage.StorageComponent c) => null; }
	public record CustomTextComponentData(string Text) : IWorldObjectComponentData;
	public record MintComponentData : IWorldObjectComponentData { public object? GetCurrency() => null; public static MintComponentData? Create(object data) => null; }
	public record DoorComponentData : IWorldObjectComponentData { public static DoorComponentData? Create(Eco.Mods.TechTree.DoorObject d) => null; }
	public class StoreCategoryData { public object GetStoreCategory(Eco.Gameplay.Components.Store.StoreComponent s, bool buy, CancellationToken ct) => new(); }
	public record StoreComponentData : IWorldObjectComponentData { public List<StoreCategoryData> Buy = new(); public List<StoreCategoryData> Sell = new(); public static StoreComponentData? Create(Eco.Gameplay.Components.Store.StoreComponent s) => null; }
	public record PluginModulesData : IWorldObjectComponentData { public void Restore(Eco.Gameplay.Components.PluginModulesComponent c, Eco.Gameplay.Players.User u, CancellationToken ct) { } public static PluginModulesData? Create(Eco.Gameplay.Components.PluginModulesComponent c) => null; }
}
