using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Base prop component for Demigod objects.</summary>
public class DemigodProp : MonoBehaviour
{
    public ReplaceablePropType propType = ReplaceablePropType.WoodenCrate1;
}

public enum ReplaceablePropType
{
    Billboard1, 
    BrickWall1, SteelWall1, GlassWall1, 
    SimpleBuilding1, SimpleBuilding2,
    SimpleFloor1,
    WoodenCrate1, WoodenBarrel1, 
    WoodenBench1, StoneBench1,
    StreetLight1,
    StoneColumn1, StoneGargoyle1, StoneLionStatue1,
    // Kept so the numbers don't shift. The game has no prop for it and leaves it alone.
    [System.Obsolete("No game prop behind it; the game ignores it.")] TrainingTarget1,

    // Voxel buildings the game swaps in when the map loads. The pivot is one ground corner of the building,
    // which extends along the placeholder's +X and +Z.
    VoxelRedBrickWalkUp, VoxelBrickTenement, VoxelBrickTenementTall, VoxelWhiteBrickApartments, VoxelTanBrickTower,
    VoxelBrickCourtyardBlock, VoxelBrickLoftWarehouse, VoxelModernResidentialTower, VoxelBrutalistSlab,
    VoxelLowOfficeBlock, VoxelGlassOfficeSlab, VoxelGlassOfficeSlabWide, VoxelGlassOfficeTower, VoxelGlassOfficeTowerWide,
    VoxelGlassLTower, VoxelGlassTTower, VoxelGlassStackTower, VoxelBandedOfficeSlab, VoxelBandedOfficeTower,
    VoxelBandedUCourt, VoxelArtDecoSpire,
}