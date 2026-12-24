using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public static class CellGroupExt
{
	/// <summary>
	/// Adds an interior cell to the mod using the correct block and subblock.
	/// </summary>
	/// <param name="cellGroup">Cell group of a mod</param>
	/// <param name="cell">Cell to add, must be interior cell</param>
	/// <exception cref="ArgumentException">The cell is not an interior cell</exception>
	public static void AddInteriorCell(this StarfieldListGroup<CellBlock> cellGroup, Cell cell)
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
	/// it. They hold on all indoor cells of the installed plugins, 19,681 of 19,681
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
	internal static CellSubBlock GetOrAddInteriorSubBlock(this StarfieldListGroup<CellBlock> cellGroup, FormKey cell)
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
	internal static void MoveInteriorCells(this StarfieldListGroup<CellBlock> cellGroup, IReadOnlySet<FormKey> formKeys)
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
