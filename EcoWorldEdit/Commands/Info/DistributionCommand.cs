using System.Text;
using Eco.Gameplay.Players;
using Eco.Gameplay.Systems.Messaging.Chat.Commands;
using Eco.Mods.WorldEdit.Commands.General;
using Eco.Mods.WorldEdit.Core.Commands;
using Eco.Mods.WorldEdit.Core.Managers;
using Eco.Mods.WorldEdit.Model;
using Eco.Mods.WorldEdit.Model.BlockData;
using Eco.Mods.WorldEdit.Utils.Eco;
using Eco.Mods.WorldEdit.Utils.Exceptions;
using Eco.Shared.Math;
using Eco.Shared.Utils;
using Eco.World.Blocks;

namespace Eco.Mods.WorldEdit.Commands.Info
{
	[ChatCommandHandler]
	internal sealed class DistributionCommand(bool Detailed, string? OutputFile) : IWorldEditCommand
	{
		public bool PreserveClipboardAnchor => true;

		[ChatSubCommand(nameof(WorldEditCommand.WorldEdit), helpText: "Shows the block distribution within the selection.", shortCut: "distr", level: ChatAuthorizationLevel.Admin)]
		public static void Distribution(User user, string type = "brief", string? fileName = null)
		{
			try
			{
				bool detailed = type.Trim().StartsWith("d", StringComparison.OrdinalIgnoreCase);
				CommandResult result = CommandDispatcher.Obj.Execute(user, new DistributionCommand(detailed, fileName));
				if (result.Result.Failed) Logging.CommandFailed("Distribution", result, user.Player);
			}
			catch (Exception exception) { Logging.Exception(exception, user.Player); }
		}

		public void Execute(CommandContext context, CancellationToken ct)
		{
			if (!context.Selection.IsSet()) throw new WorldEditCommandException("Please set both points first!");
			WorldRange selection = context.Selection.FixToWorldSize();
			Dictionary<Type, long> counts = new();
			long empty = 0;
			BlockCaptureContext captureContext = new();

			foreach (Vector3i position in selection.XYZIterInc())
			{
				ct.ThrowIfCancellationRequested();
				foreach (WorldEditBlock block in context.BlockManager.Capture(position, System.Numerics.Vector3.Zero, captureContext, ct))
				{
					Type type = block.BlockData switch
					{
						PlantBlockData plant => plant.PlantType,
						WorldObjectBlockData worldObject => worldObject.WorldObjectType,
						_ => block.BlockType,
					};
					if (type == typeof(EmptyBlock)) empty++;
					else counts[type] = counts.GetValueOrDefault(type) + 1;
				}
			}

			long total = counts.Values.Sum();
			IEnumerable<(Type Type, string Label, long Count)> rows = counts.Select(pair => (pair.Key, BlockUtils.GetBlockLabel(pair.Key), pair.Value));
			if (!Detailed)
			{
				rows = rows.GroupBy(row => row.Label.StripTags(), StringComparer.Ordinal).Select(group =>
				{
					var first = group.First();
					return (first.Type, first.Label, group.Sum(row => row.Count));
				});
			}

			StringBuilder report = new();
			report.AppendLine("Selection Info").AppendLine($"Region: {selection.min} - {selection.max}");
			report.AppendLine($"Width: {selection.WidthInc}").AppendLine($"Height: {selection.HeightInc}").AppendLine($"Length: {selection.LengthInc}");
			report.AppendLine($"Volume: {selection.VolumeInc}").AppendLine($"Empty blocks: {empty}").AppendLine($"Total blocks: {total}").AppendLine();
			foreach ((Type type, string label, long count) in rows.OrderByDescending(row => row.Count))
			{
				double percent = total == 0 ? 0 : count * 100d / total;
				report.Append(label).Append(": ").Append(count).Append(" (").Append(percent.ToString("0.##")).Append("%)");
				if (Detailed) report.Append(" [").Append(type.FullName).Append(']');
				report.AppendLine();
			}

			string reportText = report.ToString();
			if (!string.IsNullOrWhiteSpace(OutputFile))
			{
				Directory.CreateDirectory(SchematicUtils.GetSchematicDirectory());
				string safeName = SchematicUtils.SanitizeFileName(OutputFile);
				File.WriteAllText(Path.Combine(SchematicUtils.GetSchematicDirectory(), safeName + ".txt"), reportText.StripTags());
				Logging.Success($"Report saved into file with name <{safeName}.txt>", context.Player);
			}
			context.Player.OpenInfoPanel("WorldEdit Blocks Report", reportText, "WorldEditDistr");
		}
	}
}
