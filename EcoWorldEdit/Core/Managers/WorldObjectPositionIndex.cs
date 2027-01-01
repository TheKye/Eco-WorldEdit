using Eco.Gameplay.Components.Storage;
using Eco.Gameplay.Objects;
using Eco.Shared.Math;

namespace Eco.Mods.WorldEdit.Core.Managers
{
	using World = Eco.World.World;

	/// <summary>Operation-local lookup for objects which cannot always be found through WorldObjectBlocks.</summary>
	internal sealed class WorldObjectPositionIndex
	{
		private readonly Dictionary<Vector3i, HashSet<WorldObject>> _objectsByPosition = new();
		private readonly Dictionary<WorldObject, HashSet<Vector3i>> _positionsByObject = new(ReferenceEqualityComparer.Instance);

		public WorldObjectPositionIndex(IEnumerable<WorldObject> objects, CancellationToken ct)
		{
			foreach (WorldObject worldObject in objects)
			{
				ct.ThrowIfCancellationRequested();
				this.Add(worldObject, ct);
			}
		}

		public void Add(WorldObject worldObject, CancellationToken ct)
		{
			this.Remove(worldObject);
			if (worldObject.IsDestroyed || worldObject is WorldEditHighlightingObject) return;
			if (worldObject.PlacesBlocks && !worldObject.AttachedTo.IsSet && worldObject.WorldOccupancy is { Count: > 0 } && !worldObject.HasComponent<WorldStockpileComponent>()) return;

			HashSet<Vector3i> positions = new();
			if (worldObject.WorldOccupancy is { Count: > 0 } occupancy)
			{
				foreach (Vector3i position in occupancy)
				{
					ct.ThrowIfCancellationRequested();
					positions.Add(World.GetWrappedWorldPosition(position));
				}
			}
			else positions.Add(World.GetWrappedWorldPosition(worldObject.Position3i));

			this._positionsByObject.Add(worldObject, positions);
			foreach (Vector3i position in positions)
			{
				if (!this._objectsByPosition.TryGetValue(position, out HashSet<WorldObject>? objects))
				{
					objects = new(ReferenceEqualityComparer.Instance);
					this._objectsByPosition.Add(position, objects);
				}
				objects.Add(worldObject);
			}
		}

		public IEnumerable<WorldObject> Find(Vector3i position, CancellationToken ct)
		{
			position = World.GetWrappedWorldPosition(position);
			if (!this._objectsByPosition.TryGetValue(position, out HashSet<WorldObject>? objects)) yield break;
			foreach (WorldObject worldObject in objects)
			{
				ct.ThrowIfCancellationRequested();
				if (worldObject.IsDestroyed) continue;
				// Recheck the live footprint before acting on an operation-local candidate.
				bool matches = worldObject.WorldOccupancy is { Count: > 0 } occupancy
					? occupancy.Any(cell => World.GetWrappedWorldPosition(cell) == position)
					: World.GetWrappedWorldPosition(worldObject.Position3i) == position;
				if (matches) yield return worldObject;
			}
		}

		public void Remove(WorldObject worldObject)
		{
			if (!this._positionsByObject.Remove(worldObject, out HashSet<Vector3i>? positions)) return;
			foreach (Vector3i position in positions)
			{
				HashSet<WorldObject> objects = this._objectsByPosition[position];
				objects.Remove(worldObject);
				if (objects.Count == 0) this._objectsByPosition.Remove(position);
			}
		}
	}
}
