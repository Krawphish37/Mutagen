using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

public static class CellGroupExt
{
	/// <summary>
	/// Adds an interior cell to the mod using the correct block and subblock.
	/// </summary>
	/// <param name="cellGroup">Cell group of a mod</param>
	/// <param name="cell">Cell to add, must be interior cell</param>
	/// <exception cref="ArgumentException">The cell is not an interior cell</exception>
	public static void AddInteriorCell(this Fallout4ListGroup<CellBlock> cellGroup, Cell cell)
	{
		if (((cell.Flags ?? 0) & Cell.Flag.IsInteriorCell) == 0) throw new ArgumentException(nameof(cell));

		cellGroup.GetOrAddInteriorSubBlock(cell.FormKey).Cells.Add(cell);
	}

	/// <summary>
	/// A cell of a mod's indoor cells as it is written: with the flag that says so. A program that puts one in there without it gets it in
	/// the file, and its cell stays as it is. Of the 29,817 indoor cells of the installed plugins every whole one has it. A deleted cell and a
	/// partial form are left as they are: 45 partial forms of Fallout 4 hold flags without it, 11 more and Starfield's 51 hold none
	/// </summary>
	internal static ICellGetter WithInteriorFlag(this ICellGetter cell)
	{
		if (cell.Flags is { } flags && (flags & Cell.Flag.IsInteriorCell) != 0
			|| PresentFields.IsSparse(cell)
			|| OrphanedSubgroupStandIns.IsStandIn(cell))
		{
			return cell;
		}

		var ret = cell.DeepCopy();
		ret.Flags = (ret.Flags ?? 0) | Cell.Flag.IsInteriorCell;
		return ret;
	}

	/// <summary>
	/// The numbers of the block and sub-block that an interior cell belongs in: the last decimal digit of its FormID, and the digit before
	/// it. They hold on all indoor cells of the installed plugins, 5,869 of 5,869
	/// </summary>
	private static (int Block, int SubBlock) GetInteriorBlockNumbers(FormKey cell)
	{
		// Formula as it can be seen here https://en.uesp.net/wiki/Skyrim_Mod:Mod_File_Format/CELL
		var formKeyID = (int) cell.ID;
		return (formKeyID % 10, formKeyID / 10 % 10);
	}

	/// <summary>
	/// The sub-block that an interior cell belongs in by its FormKey. It is made if it isn't there, and its block too
	/// </summary>
	internal static CellSubBlock GetOrAddInteriorSubBlock(this Fallout4ListGroup<CellBlock> cellGroup, FormKey cell)
	{
		var (blockNumber, subBlockNumber) = GetInteriorBlockNumbers(cell);

		// Get or add block
		var block = cellGroup.FirstOrDefault(b => b.BlockNumber == blockNumber);
		if (block is null)
		{
			block = new CellBlock
			{
				BlockNumber = blockNumber,
				GroupType = GroupTypeEnum.InteriorCellBlock,
			};
			cellGroup.Add(block);
		}

		// Get or add subblock
		var subBlock = block.SubBlocks.FirstOrDefault(b => b.BlockNumber == subBlockNumber);
		if (subBlock is null)
		{
			subBlock = new CellSubBlock
			{
				BlockNumber = subBlockNumber,
				GroupType = GroupTypeEnum.InteriorCellSubBlock,
			};
			block.SubBlocks.Add(subBlock);
		}

		return subBlock;
	}

	/// <summary>
	/// Moves interior cells that got a new FormKey where they stand to the block and sub-block they belong in now. A block or
	/// sub-block that is empty then goes. Cells that aren't named stay where they are
	/// </summary>
	/// <param name="cellGroup">Cell group of a mod</param>
	/// <param name="formKeys">The new FormKeys</param>
	internal static void MoveInteriorCells(this Fallout4ListGroup<CellBlock> cellGroup, IReadOnlySet<FormKey> formKeys)
	{
		foreach (var block in cellGroup.Records.ToArray())
		{
			foreach (var subBlock in block.SubBlocks.ToArray())
			{
				var moving = subBlock.Cells
					.Where(cell => formKeys.Contains(cell.FormKey)
						&& GetInteriorBlockNumbers(cell.FormKey) != (block.BlockNumber, subBlock.BlockNumber))
					.ToArray();
				if (moving.Length == 0) continue;

				subBlock.Cells.SetTo(subBlock.Cells.Where(cell => !moving.Any(x => ReferenceEquals(x, cell))).ToArray());
				if (subBlock.Cells.Count == 0)
				{
					block.SubBlocks.SetTo(block.SubBlocks.Where(x => !ReferenceEquals(x, subBlock)).ToArray());
				}
				foreach (var cell in moving)
				{
					cellGroup.GetOrAddInteriorSubBlock(cell.FormKey).Cells.Add(cell);
				}
			}

			if (block.SubBlocks.Count == 0)
			{
				cellGroup.Records.SetTo(cellGroup.Records.Where(x => !ReferenceEquals(x, block)).ToArray());
			}
		}
	}
}

internal static class CellPreCombinedExt
{
	/// <summary>
	/// Takes from a cell what goes with its files of combined meshes and visibility, for a cell that got a new FormID. The names of the files
	/// carry it (Meshes\PreCombined\DLCCoast.esm\00000BF4_01B8656E_OC.NIF, Vis\DLCCoast.esm\00000B1B.uvd): for the new one there are none,
	/// and the objects listed as combined would be missing. Without the list the game draws each by itself
	/// </summary>
	internal static void LeavePreCombinedFiles(this ICell cell)
	{
		cell.CombinedMeshes = null;
		cell.CombinedMeshReferences = null;
		cell.PreCombinedFilesTimestamp = null;
		cell.LeavePreVisFile();
	}

	/// <summary>Takes from a cell what goes with its visibility file</summary>
	internal static void LeavePreVisFile(this ICell cell)
	{
		cell.PreVisReferences = null;
		cell.PreVisFilesTimestamp = null;
		cell.InPreVisFileOf.Clear();
	}

	/// <summary>
	/// Takes objects that got a new FormID from the list of those that the cell's visibility file knows. The file names them by the old one:
	/// Vis\DLCCoast.esm\00000B1B.uvd holds the FormIDs of all 68 objects that its nine cells list. By its code the game leaves it to the file whether a listed
	/// object is seen, and would never draw one that the file doesn't name. Without its entry it is drawn by itself, and the file still serves the others
	/// </summary>
	internal static void LeavePreVisReferences(this ICell cell, IReadOnlySet<FormKey> formKeys)
	{
		if (cell.PreVisReferences is not { } references) return;
		if (references.RemoveAll(x => formKeys.Contains(x.FormKey)) > 0 && references.Count == 0) cell.PreVisReferences = null;
	}
}
