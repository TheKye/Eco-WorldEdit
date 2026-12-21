using System.Numerics;
using Eco.Core.Utils;
using Eco.Gameplay.Blocks;
using Eco.Gameplay.Items;
using Eco.Gameplay.Objects;
using Eco.Gameplay.Settlements.ClaimStakes.Internal;
using Eco.Mods.WorldEdit.Core.Commands;
using Eco.Mods.WorldEdit.Utils.Eco;
using Eco.Mods.WorldEdit.Utils.Exceptions;
using Eco.Shared.IoC;
using Eco.Shared.Math;
using Eco.Shared.Painting;
using Eco.Shared.Utils;
using Eco.Simulation;
using Eco.Simulation.Agents;
using Eco.World.Blocks;
using Eco.World.Color;

namespace Eco.Mods.WorldEdit.Core.Managers
{
	using World = Eco.World.World;

	internal sealed partial class BlockManager
	{
		private readonly UserSession _userSession;
		private readonly CommandChangeSet _changes;
		private readonly BlockCaptureContext _undoCaptureContext = new();
		private WorldObjectPositionIndex? _worldObjectPositions;

		public BlockManager(UserSession userSession, CommandChangeSet changes)
		{
			this._userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
			this._changes = changes ?? throw new ArgumentNullException(nameof(changes));
		}

		public bool TrySetBlock(Type blockType, Vector3i position, CancellationToken ct = default)
		{
			ct.ThrowIfCancellationRequested();
			if (this.HasPendingBatch) throw new InvalidOperationException("Commit the pending block batch before applying an immediate block change.");
			ValidateBlockType(blockType);
			if (!WorldHeight.IsValid(position.Y))
			{
				Logging.Warning($"Skipped setting block {blockType} at {position}: height is outside the world.");
				return false;
			}
			if (IsImpenetrable(position))
			{
				Logging.Warning($"Skipped setting block {blockType} at {position}: position is impenetrable.");
				return false;
			}

			Result canCreate = StrangeItemProtection.CanCreateBlock(this._userSession.User, blockType);
			if (canCreate.Failed)
			{
				Logging.Warning($"Skipped setting block {blockType} at {position}: StrangeItemProtection denied creation. {canCreate.Message.Trim()}", this._userSession.Player);
				return false;
			}

			this.CaptureChange(position, ct);
			this.ClearPosition(position, true, cancellationToken: ct);
			ct.ThrowIfCancellationRequested();
			World.SetBlock(blockType, position);
			this._changes.RegisterChangedBlock(position);
			StrangeItemProtection.IncrementUsedBlock(this._userSession.User, blockType);
			return true;
		}

		public bool TrySetColor(Vector3i position, ByteColor color, CancellationToken ct = default)
		{
			ct.ThrowIfCancellationRequested();
			if (!WorldHeight.IsValid(position.Y)) return false;
			if (IsImpenetrable(position) || World.GetBlock(position) is not IColoredBlock) return false;
			this.CaptureChange(position, ct);
			if (color.A == 0) BlockColorManager.Obj.ClearPaint(position);
			else BlockColorManager.Obj.SetPaint(position, BlockPaintLayers.AllFaces(new PaintLayer(PaintLayer.SolidPattern, 0, color)));
			this._changes.RegisterChangedBlock(position);
			return true;
		}

		public bool TryGrowPlant(Vector3i position, CancellationToken ct = default)
		{
			ct.ThrowIfCancellationRequested();
			if (!WorldHeight.IsValid(position.Y)) return false;
			Plant? plant = EcoSim.PlantSim.GetPlant(position);
			if (plant is null || plant.Position != position) return false;
			this.CaptureChange(position, ct);
			plant.GrowthPercent = 1f;
			plant.Tended = true;
			plant.Tick();
			this._changes.RegisterChangedBlock(position);
			return true;
		}

		private bool ClearPosition(Vector3i position, bool deleteBlock, WorldObject? protectedObject = null, CancellationToken cancellationToken = default, IReadOnlySet<WorldObject>? protectedObjects = null)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (!WorldHeight.IsValid(position.Y)) return false;
			if (IsImpenetrable(position))
			{
				Logging.Warning($"Skipped clearing position {position}: position is impenetrable.");
				return false;
			}
			bool destroyed = false;
			foreach (WorldObject worldObject in this.FindWorldObjectsAt(position, cancellationToken).ToArray())
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (ReferenceEquals(worldObject, protectedObject) || protectedObjects?.Contains(worldObject) == true) continue;
				destroyed |= this.DestroyWorldObject(worldObject, position, cancellationToken);
			}
			// Destroying a container can change the block at this position.
			Block block = World.GetBlock(position);
			if (block is EmptyBlock) return destroyed;

			if (block is WorldObjectManyBlock manyBlock)
			{
				List<WorldObject> objectsToDestroy = manyBlock.Objects.Where(x => !ReferenceEquals(x, protectedObject) && protectedObjects?.Contains(x) != true && !IsIgnoredWorldObject(x)).ToList();
				foreach (WorldObject worldObject in objectsToDestroy)
				{
					cancellationToken.ThrowIfCancellationRequested();
					destroyed |= this.DestroyWorldObject(worldObject, position, cancellationToken);
				}
				return destroyed;
			}

			if (block is WorldObjectBlock worldObjectBlock)
			{
				WorldObject worldObject = worldObjectBlock.WorldObjectHandle.Object;
				if (ReferenceEquals(worldObject, protectedObject) || protectedObjects?.Contains(worldObject) == true || IsIgnoredWorldObject(worldObject)) return destroyed;
				return this.DestroyWorldObject(worldObject, position, cancellationToken) || destroyed;
			}

			if (!deleteBlock) return destroyed;

			if (BlockUtils.IsPlantBlock(block))
			{
				Plant? plant = EcoSim.PlantSim.GetPlant(position);
				if (plant is null) return destroyed;
				EcoSim.PlantSim.DestroyPlant(plant, DeathType.DivineIntervention, true);
				this._changes.RegisterChangedBlock(position);
				return true;
			}

			if (BlockContainerManager.Obj.IsBlockContained(position)) return destroyed;

			if (block is IWaterBlock)
			{
				World.DeleteBlock(position, false);
				this._changes.RegisterChangedBlock(position);
				return true;
			}

			World.DeleteBlock(position);
			this._changes.RegisterChangedBlock(position);
			StrangeItemProtection.DecrementUsed(this._userSession.User, block);
			return true;
		}

		private void CaptureChange(Vector3i position, CancellationToken ct = default)
		{
			ct.ThrowIfCancellationRequested();
			if (!this._changes.TryBeginCapture(position)) return;
			this._changes.AddCapturedBlocks(this.Capture(position, Vector3.Zero, this._undoCaptureContext, ct));
		}

		private IEnumerable<WorldObject> FindWorldObjectsAt(Vector3i position, CancellationToken ct = default)
		{
			this._worldObjectPositions ??= new(ServiceHolder<IWorldObjectManager>.Obj.All, ct);
			return this._worldObjectPositions.Find(position, ct);
		}

		private bool DestroyWorldObject(WorldObject worldObject, Vector3i position, CancellationToken ct)
		{
			bool destroyed = false;
			// Eco detaches children when their parent is destroyed. Remove them first,
			// after CaptureWorldObject has preserved the hierarchy in the snapshot.
			foreach (WorldObject attached in worldObject.AllAttachedRecursiveAndSelf().Reverse().ToArray())
			{
				ct.ThrowIfCancellationRequested();
				if (attached.IsDestroyed || IsIgnoredWorldObject(attached)) continue;
				Item? creatingItem = WorldObjectItem.GetCreatingItemTemplateFromType(attached.GetType());
				try { attached.Destroy(); }
				finally
				{
					// Preserve recovery even if Eco throws after removing the object.
					if (attached.IsDestroyed)
					{
						this._worldObjectPositions?.Remove(attached);
						this._changes.RegisterChangedBlock(position);
						destroyed = true;
						if (creatingItem is not null) StrangeItemProtection.DecrementUsedItem(this._userSession.User, creatingItem);
					}
				}
				// Eco's return value describes whether the object was already destroyed.
				if (!attached.IsDestroyed) throw new WorldEditCommandException($"Unable to destroy WorldObject {attached.GetType()} at {position}.");
			}
			return destroyed;
		}

		private static bool IsIgnoredWorldObject(WorldObject? worldObject) => worldObject is WorldEditHighlightingObject;
		private static bool IsIgnoredWorldObjectType(Type worldObjectType) => worldObjectType == typeof(WorldEditHighlightingObject);
		private static bool IsClaimStakeWorldObjectType(Type worldObjectType) => worldObjectType.DerivesFrom<ClaimStakeObjectBase>();

		private static Vector3i ToBlockPosition(Vector3 position)
		{
			if (!BlockUtils.TryGetBlockPosition(position, out Vector3i blockPosition)) throw new WorldEditCommandException($"Position {position} is not aligned to the block grid.");
			return blockPosition;
		}

		public static bool IsImpenetrable(Vector3i position) => position.Y < 0 || World.GetBlock(position).Is<Impenetrable>();

		private static void ValidateBlockType(Type blockType)
		{
			ArgumentNullException.ThrowIfNull(blockType);
			if (!typeof(Block).IsAssignableFrom(blockType)) throw new ArgumentOutOfRangeException(nameof(blockType), blockType, "Type must derive from Block.");
		}
	}
}
