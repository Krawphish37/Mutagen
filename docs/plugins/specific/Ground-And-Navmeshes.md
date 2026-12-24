# Ground, Navmeshes and Regions

These records hold several tables that describe the same thing twice. Mutagen writes most of them as they stand, so a program that changes one of them has to change the other. What Mutagen does by itself is said where it does.

## Landscape

- The normals (`VertexNormals`) are signed: each part goes from -127 to 127, and the three together have the length 127. They are `P3Int16` in the code and one signed byte each in the file, so a save refuses a number outside -128 to 127. The vertex colors are unsigned.
- The record's flags (`Flags`, in Fallout 4 the first byte of `DATA`) say whether it holds normals and heights (0x1), vertex colors (0x2) and texture layers (0x4). The games skip a part whose flag is off, so Mutagen sets the flag of each part that it writes. It takes none off.
- In Fallout 4 `MPCDs` is ready-made collision, and the game uses it in place of the one it would make from the heights. A program that changes the heights of such a record has to empty the list. The 39 that exist are in `Fallout4.esm`.

## Navmeshes

- The grid holds the triangles that touch each square of the ground, and the game finds the triangle under a point with it. A program that adds, moves or removes triangles has to make the grid again: `GridSize` x `GridSize` lists, row by row from the lowest Y, each row from the lowest X. (Skyrim: `NavmeshGrid` holds the same lists as bytes, each a 4-byte count and the 2-byte numbers.) Fallout 4's writer refuses more lists than that, and writes fewer as they are, because a file can hold fewer. Starfield's refuses both. Fallout 3 and New Vegas make a new grid themselves when `Divisor` is 0.
- `EdgeLink_0_1` and its two neighbors hold the number of the neighboring triangle, or, with the edge's flag, the number of an entry of `EdgeLinks`. -1 is no neighbor, and a new triangle starts with that. Two edges can't share an entry of `EdgeLinks`.
- `CoverTriangleMappings`: `TriangleEdge` is the triangle's number x 4 + the edge (0 to 2), `CoverIndex` is the place in the geometry's `Cover` list.

## The map of navmeshes (NavigationMeshInfoMap)

- `StandardLinks` and `PreferredLinks` of an entry name the navmeshes that the navmesh's own `EdgeLinks` lead to.
- `PreferredPathing` holds ready-made long paths between N navmeshes: N numbers in `NavmeshTree`, and N x N paths in `NavmeshSets`, the one from number i to number j at N x i + j. A later plugin's replaces an earlier one as a whole in Fallout 4, so leave it null where nothing is to change; an empty one takes all paths away.
- In Fallout 3 and New Vegas each entry of `Connections` needs an entry of `Infos` for the same navmesh, in the same record or in an earlier plugin. The game stops reading the map at the first that has none.

## Regions

- `Priority` goes from 0 to 100, and the region with the highest one wins at a place where several lie. A new one starts with 50, as in Fallout 4, Fallout 3 and New Vegas themselves.
- In Fallout 3 and New Vegas an icon belongs to the region's land part: `Land.LandIcon`. `Region.Icons` stands in front of all parts, where the game gives it to none.

## Collections of statics

- The games keep one list of placements for each static of a `StaticCollection`. Give each static one part with all its placements: of two parts with the same static only the later one counts.
