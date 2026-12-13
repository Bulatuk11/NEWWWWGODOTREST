import fs from 'fs';
import path from 'path';
import { DatabaseSync } from 'node:sqlite';
import { installDomShims, SoftwareCanvas } from './canvas2d_shim.ts';

// Install Canvas2D / FileReader / ImageData shims BEFORE importing Three.js or browser game modules.
installDomShims();

import * as THREE from 'three';
import { GLTFExporter } from 'three/examples/jsm/exporters/GLTFExporter.js';

import { createMaterialBank, type MaterialBank } from '../../src/game/materials.ts';
import { buildDetailedFirearmMesh, applyWeaponAttachments, resolveWeaponMaterials } from '../../src/game/weapons3d.ts';
import {
  ResourceNodeRenderer,
  createStructureMesh,
  createContainerMesh,
  createCharacterMesh,
  createVehicleMesh,
  createHelicopterMesh,
} from '../../src/game/models.ts';
import { buildWorldMonuments } from '../../src/game/monuments.ts';
import { buildThirdPersonItemMesh } from '../../src/game/characters.ts';
import { getViewmodelPoseConfig } from '../../src/game/viewmodel.ts';
import { getItemHoldProfile } from '../../src/game/itemHoldProfiles.ts';
import {
  DEFAULT_AUDIO_SETTINGS,
  DEFAULT_CONTROLS_SETTINGS,
  DEFAULT_CROSSHAIR_SETTINGS,
  DEFAULT_GRAPHICS_SETTINGS,
  DEFAULT_INTERFACE_SETTINGS,
  DEFAULT_SENSITIVITY_SETTINGS,
  GRAPHICS_PRESETS,
} from '../../src/game/settings.ts';

import {
  ACHIEVEMENTS,
  ATTACHMENT_SLOT_LABELS,
  ATTACHMENT_SLOT_ORDER,
  BUILDING_CONFIG,
  BUILD_RADIAL_ORDER,
  CAMPFIRE_COOK_MAP,
  ITEMS,
  RECIPES,
  RECYCLER_YIELDS,
  RUST_CRAFT_CATEGORIES,
  STATION_SMELT_MAP,
  TIER_HP_MULTIPLIER,
  TIER_LABELS,
  TIER_UPGRADE_COST,
  TRADER_OFFERS,
  VEHICLE_CONFIG,
  WEAPON_ALLOWED_SLOTS,
} from '../../src/shared/items.ts';
import { TECH_TREE_WB1, TECH_TREE_WB2, TECH_TREE_WB3 } from '../../src/shared/researchTree.ts';
import {
  DEFAULT_WORKSHOP_SKINS,
  SKIN_CATEGORIES,
  SKIN_PATTERNS,
  SKIN_TARGET_OPTIONS,
} from '../../src/shared/skins.ts';
import {
  CHARACTER_DEFS,
  DEFAULT_CHARACTER_ID,
  DEFAULT_HAIR_STYLE,
  EQUIP_SLOTS,
  HAIR_STYLE_DEFS,
  MAX_HUNGER,
  MAX_THIRST,
  type ContainerType,
  type NpcType,
  type StructureType,
} from '../../src/shared/types.ts';
import {
  DEFAULT_WORLD_SEED,
  GRID_SIZE,
  MAP_GRID_COLS,
  MISSILE_SILO_POS,
  OIL_RIG_POS,
  POIS,
  WALL_HEIGHT,
  WATER_LEVEL,
  WORLD_HALF_SIZE,
  WORLD_MICRO_POIS,
  getBridgeSites,
  getRoadPolylines,
  getWaterfallSites,
  initWorldSeed,
} from '../../src/shared/world.ts';
import { BARREL_BREAK_MAX_HP, LOOT_CONFIGS } from '../../server/lootConfig.ts';

const ROOT = path.resolve(import.meta.dirname, '..', '..');
const GODOT_DIR = path.join(ROOT, 'godot');
const DATA_DIR = path.join(GODOT_DIR, 'data');
const TEX_PBR_DIR = path.join(GODOT_DIR, 'assets', 'textures', 'pbr');
const MODELS_DIR = path.join(GODOT_DIR, 'assets', 'models');

function ensureDir(dir: string) {
  fs.mkdirSync(dir, { recursive: true });
}

function writeJson(filePath: string, data: unknown) {
  ensureDir(path.dirname(filePath));
  fs.writeFileSync(filePath, JSON.stringify(data, null, 2), 'utf8');
}

async function exportGlb(object: THREE.Object3D, outPath: string): Promise<number> {
  ensureDir(path.dirname(outPath));
  const exporter = new GLTFExporter();
  const ab = (await exporter.parseAsync(object, { binary: true, onlyVisible: false })) as ArrayBuffer;
  const buf = Buffer.from(ab);
  fs.writeFileSync(outPath, buf);
  return buf.length;
}

function saveCanvasTexturePng(tex: THREE.Texture | null | undefined, outPath: string): boolean {
  if (!tex || !tex.image) return false;
  const img = tex.image as any;
  if (typeof img.toPngBuffer === 'function') {
    ensureDir(path.dirname(outPath));
    fs.writeFileSync(outPath, img.toPngBuffer());
    return true;
  }
  return false;
}

function exportPbrMaterialBank(bank: MaterialBank, skipPngs: boolean) {
  ensureDir(TEX_PBR_DIR);
  const manifest: Record<string, any> = {};

  const entries: [string, THREE.MeshStandardMaterial][] = [];
  for (const [tierKey, mat] of Object.entries(bank.tiers)) {
    entries.push([`tiers_${tierKey}`, mat]);
  }
  const skipKeys = new Set(['tiers', 'waterUniforms', 'waterNormal', 'dispose']);
  for (const [key, val] of Object.entries(bank)) {
    if (skipKeys.has(key)) continue;
    if (val && (val as THREE.Material).isMaterial) {
      entries.push([key, val as THREE.MeshStandardMaterial]);
    }
  }

  let pngCount = 0;
  for (const [name, mat] of entries) {
    mat.name = `bank:${name}`;
    if (!skipPngs) {
      const matDir = path.join(TEX_PBR_DIR, name);
      const texPaths: Record<string, string> = {};

      if (saveCanvasTexturePng(mat.map, path.join(matDir, 'albedo.png'))) {
        texPaths.albedo = `res://assets/textures/pbr/${name}/albedo.png`;
        pngCount++;
      }
      if (saveCanvasTexturePng(mat.normalMap, path.join(matDir, 'normal.png'))) {
        texPaths.normal = `res://assets/textures/pbr/${name}/normal.png`;
        pngCount++;
      }
      if (saveCanvasTexturePng(mat.roughnessMap, path.join(matDir, 'roughness.png'))) {
        texPaths.roughness = `res://assets/textures/pbr/${name}/roughness.png`;
        pngCount++;
      }
      if (saveCanvasTexturePng(mat.aoMap, path.join(matDir, 'ao.png'))) {
        texPaths.ao = `res://assets/textures/pbr/${name}/ao.png`;
        pngCount++;
      }
      if (saveCanvasTexturePng(mat.metalnessMap, path.join(matDir, 'metalness.png'))) {
        texPaths.metalness = `res://assets/textures/pbr/${name}/metalness.png`;
        pngCount++;
      }

      const rep = mat.map?.repeat ?? mat.normalMap?.repeat;
      manifest[name] = {
        materialName: mat.name,
        color: `#${mat.color.getHexString()}`,
        roughness: mat.roughness,
        metalness: mat.metalness,
        emissive: mat.emissive ? `#${mat.emissive.getHexString()}` : '#000000',
        emissiveIntensity: mat.emissiveIntensity ?? 0,
        transparent: Boolean(mat.transparent),
        opacity: mat.opacity,
        alphaTest: mat.alphaTest ?? 0,
        doubleSided: mat.side === THREE.DoubleSide,
        uvRepeat: rep ? [rep.x, rep.y] : [1, 1],
        textures: texPaths,
      };
    }
  }

  if (!skipPngs) {
    if (saveCanvasTexturePng(bank.waterNormal, path.join(TEX_PBR_DIR, 'water_normal.png'))) {
      pngCount++;
    }
    writeJson(path.join(DATA_DIR, 'materials.json'), manifest);
    console.log(`[PBR] Exported ${Object.keys(manifest).length} materials and ${pngCount} PNG textures.`);
  } else {
    console.log(`[PBR] Tagged ${entries.length} materials (reusing existing baked PNGs).`);
  }

  // Strip textures before GLB export so GLBs remain compact and reuse shared PBR textures via `bank:<name>`!
  for (const [, mat] of entries) {
    mat.map = null;
    mat.normalMap = null;
    mat.roughnessMap = null;
    mat.aoMap = null;
    mat.metalnessMap = null;
  }
}

function stripMeshTexturesPreserveNames(root: THREE.Object3D) {
  root.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh) return;
    const mats = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    for (const m of mats) {
      if (!m) continue;
      const std = m as THREE.MeshStandardMaterial;
      if (std.map) std.map = null;
      if (std.normalMap) std.normalMap = null;
      if (std.roughnessMap) std.roughnessMap = null;
      if (std.aoMap) std.aoMap = null;
      if (std.metalnessMap) std.metalnessMap = null;
    }
  });
}

function exportJsonDataTables() {
  initWorldSeed(DEFAULT_WORLD_SEED);

  const viewmodelPoses: Record<string, any> = {};
  const itemHoldProfiles: Record<string, any> = {};
  for (const id of Object.keys(ITEMS)) {
    viewmodelPoses[id] = getViewmodelPoseConfig(id);
    itemHoldProfiles[id] = getItemHoldProfile(id);
  }

  writeJson(path.join(DATA_DIR, 'items.json'), {
    maxHunger: MAX_HUNGER,
    maxThirst: MAX_THIRST,
    items: ITEMS,
    recipes: RECIPES,
    traderOffers: TRADER_OFFERS,
    buildingConfig: BUILDING_CONFIG,
    buildRadialOrder: BUILD_RADIAL_ORDER,
    tierHpMultiplier: TIER_HP_MULTIPLIER,
    tierUpgradeCost: TIER_UPGRADE_COST,
    tierLabels: TIER_LABELS,
    achievements: ACHIEVEMENTS,
    vehicleConfig: VEHICLE_CONFIG,
    rustCraftCategories: RUST_CRAFT_CATEGORIES,
    attachmentSlotOrder: ATTACHMENT_SLOT_ORDER,
    attachmentSlotLabels: ATTACHMENT_SLOT_LABELS,
    weaponAllowedSlots: WEAPON_ALLOWED_SLOTS,
    equipSlots: EQUIP_SLOTS,
    campfireCookMap: CAMPFIRE_COOK_MAP,
    stationSmeltMap: STATION_SMELT_MAP,
    recyclerYields: RECYCLER_YIELDS,
    viewmodelPoses,
    itemHoldProfiles,
  });

  writeJson(path.join(DATA_DIR, 'research_tree.json'), {
    wb1: TECH_TREE_WB1,
    wb2: TECH_TREE_WB2,
    wb3: TECH_TREE_WB3,
  });

  writeJson(path.join(DATA_DIR, 'loot_config.json'), {
    barrelBreakMaxHp: BARREL_BREAK_MAX_HP,
    configs: LOOT_CONFIGS,
  });

  writeJson(path.join(DATA_DIR, 'world_config.json'), {
    worldHalfSize: WORLD_HALF_SIZE,
    waterLevel: WATER_LEVEL,
    gridSize: GRID_SIZE,
    wallHeight: WALL_HEIGHT,
    mapGridCols: MAP_GRID_COLS,
    defaultWorldSeed: DEFAULT_WORLD_SEED,
    missileSiloPos: MISSILE_SILO_POS,
    oilRigPos: OIL_RIG_POS,
    pois: POIS,
    microPois: WORLD_MICRO_POIS,
    roadPolylines: getRoadPolylines(),
    waterfallSites: getWaterfallSites(),
    bridgeSites: getBridgeSites(),
  });

  writeJson(path.join(DATA_DIR, 'skins.json'), {
    categories: SKIN_CATEGORIES,
    patterns: SKIN_PATTERNS,
    targetOptions: SKIN_TARGET_OPTIONS,
    defaultWorkshopSkins: DEFAULT_WORKSHOP_SKINS,
  });

  writeJson(path.join(DATA_DIR, 'characters.json'), {
    characters: CHARACTER_DEFS,
    hairStyles: HAIR_STYLE_DEFS,
    defaultCharacterId: DEFAULT_CHARACTER_ID,
    defaultHairStyle: DEFAULT_HAIR_STYLE,
  });

  writeJson(path.join(DATA_DIR, 'settings_defaults.json'), {
    audio: DEFAULT_AUDIO_SETTINGS,
    graphics: DEFAULT_GRAPHICS_SETTINGS,
    graphicsPresets: GRAPHICS_PRESETS,
    controls: DEFAULT_CONTROLS_SETTINGS,
    sensitivity: DEFAULT_SENSITIVITY_SETTINGS,
    crosshair: DEFAULT_CROSSHAIR_SETTINGS,
    interface: DEFAULT_INTERFACE_SETTINGS,
  });

  console.log(`[JSON] Exported all data tables (${Object.keys(ITEMS).length} items, ${RECIPES.length} recipes, ${POIS.length} POIs).`);
}

function consolidateSqliteDbs() {
  const srcDataDir = path.join(ROOT, 'data');
  const dbFiles = fs.readdirSync(srcDataDir).filter((f) => f.endsWith('.db'));
  let copied = 0;
  for (const file of dbFiles) {
    const src = path.join(srcDataDir, file);
    const dst = path.join(DATA_DIR, file);
    if (fs.existsSync(dst)) fs.unlinkSync(dst);
    const db = new DatabaseSync(src, { readOnly: true });
    try {
      db.exec(`VACUUM INTO '${dst.replace(/'/g, "''")}'`);
    } finally {
      db.close();
    }
    copied++;
  }
  console.log(`[SQLite] Consolidated ${copied} standalone .db files into godot/data/.`);
}

function nameUserDataPivots(group: THREE.Group) {
  const ud = group.userData;
  if (ud.pivot instanceof THREE.Object3D) ud.pivot.name = 'doorPivot';
  if (ud.leftPivot instanceof THREE.Object3D) ud.leftPivot.name = 'leftPivot';
  if (ud.rightPivot instanceof THREE.Object3D) ud.rightPivot.name = 'rightPivot';
  if (ud.lidPivot instanceof THREE.Object3D) ud.lidPivot.name = 'lidPivot';
  if (ud.steerWheel instanceof THREE.Object3D) ud.steerWheel.name = 'steerWheel';
  if (ud.propeller instanceof THREE.Object3D) ud.propeller.name = 'propeller';
  if (ud.mainRotor instanceof THREE.Object3D) ud.mainRotor.name = 'mainRotor';
  if (ud.tailRotor instanceof THREE.Object3D) ud.tailRotor.name = 'tailRotor';
  if (Array.isArray(ud.wheels)) {
    ud.wheels.forEach((w: THREE.Object3D, idx: number) => {
      if (w) w.name = `wheel_${idx}`;
    });
  }
  if (Array.isArray(ud.frontWheels)) {
    ud.frontWheels.forEach((w: THREE.Object3D, idx: number) => {
      if (w) w.name = `frontWheel_${idx}`;
    });
  }
}

async function exportAll3DModels(bank: MaterialBank) {
  let glbCount = 0;

  // 1. Detailed Firearms + Bows + Tools + Consumables + Keycards -> models/weapons/*.glb
  const firearmIds = [
    'rocket_launcher',
    'assault_rifle',
    'lr300',
    'semi_auto_rifle',
    'bolt_sniper',
    'mp5',
    'smg',
    'pump_shotgun',
    'waterpipe_shotgun',
    'revolver',
    'm92_pistol',
  ];
  const weaponMeta: Record<string, any> = {};

  for (const wid of firearmIds) {
    const built = buildDetailedFirearmMesh(wid, bank);
    built.root.name = wid;
    if (built.removableMag) built.removableMag.name = 'removableMag';
    if (built.shotgunPump) built.shotgunPump.name = 'shotgunPump';
    stripMeshTexturesPreserveNames(built.root);
    const bytes = await exportGlb(built.root, path.join(MODELS_DIR, 'weapons', `${wid}.glb`));
    weaponMeta[wid] = {
      gripOrigin: built.gripOrigin,
      muzzlePos: built.muzzlePos,
      magRestY: built.magRestY,
      pumpRestZ: built.pumpRestZ,
      hasRemovableMag: Boolean(built.removableMag),
      hasShotgunPump: Boolean(built.shotgunPump),
      bytes,
    };
    glbCount++;
  }

  // Export individual attachments cleanly
  const attachmentIds = [
    'holo_sight',
    'handmade_sight',
    'silencer',
    'weapon_flashlight',
    'laser_sight',
    'extended_mag',
  ];
  const mats = resolveWeaponMaterials(bank);
  for (const modId of attachmentIds) {
    const dummyBuilt = buildDetailedFirearmMesh('assault_rifle', bank);
    applyWeaponAttachments(dummyBuilt, [modId], mats, { lightOn: true, isViewmodel: false });
    // Find whichever socket received children
    const socket =
      dummyBuilt.sockets.optic.children.length > 0
        ? dummyBuilt.sockets.optic
        : dummyBuilt.sockets.muzzle.children.length > 0
          ? dummyBuilt.sockets.muzzle
          : dummyBuilt.sockets.underbarrel.children.length > 0
            ? dummyBuilt.sockets.underbarrel
            : dummyBuilt.sockets.mag;
    const modGroup = new THREE.Group();
    modGroup.name = modId;
    while (socket.children.length > 0) {
      modGroup.add(socket.children[0]);
    }
    stripMeshTexturesPreserveNames(modGroup);
    await exportGlb(modGroup, path.join(MODELS_DIR, 'weapons', `att_${modId}.glb`));
    glbCount++;
  }

  // Export all non-firearm handheld items (bows, melee, tools, medical, explosives, keycards, consumables)
  const handheldIds = Object.keys(ITEMS).filter((id) => {
    if (firearmIds.includes(id)) return false;
    const cat = ITEMS[id].category;
    return (
      cat === 'weapon' ||
      cat === 'tool' ||
      cat === 'medical' ||
      cat === 'explosive' ||
      cat === 'keycard' ||
      cat === 'building'
    );
  });

  for (const itemId of handheldIds) {
    const meshGroup = buildThirdPersonItemMesh(itemId, bank, null, undefined, true);
    meshGroup.name = itemId;
    stripMeshTexturesPreserveNames(meshGroup);
    await exportGlb(meshGroup, path.join(MODELS_DIR, 'weapons', `${itemId}.glb`));
    glbCount++;
  }

  writeJson(path.join(DATA_DIR, 'weapon_meta.json'), weaponMeta);

  // 2. All 30 Structure Types -> models/structures/*.glb
  const structureTypes = new Set<StructureType>();
  for (const st of BUILD_RADIAL_ORDER) structureTypes.add(st);
  for (const item of Object.values(ITEMS)) {
    if (item.deployStructureType) structureTypes.add(item.deployStructureType);
  }
  for (const st of Object.keys(BUILDING_CONFIG) as StructureType[]) {
    structureTypes.add(st);
  }

  for (const st of structureTypes) {
    const sg = createStructureMesh(st, 'wood', bank, {
      isOpen: false,
      hasCodeLock: st === 'door' || st === 'double_door',
      isLocked: true,
    });
    sg.name = st;
    nameUserDataPivots(sg);
    stripMeshTexturesPreserveNames(sg);
    await exportGlb(sg, path.join(MODELS_DIR, 'structures', `${st}.glb`));
    glbCount++;
  }

  // 3. All Container Types -> models/containers/*.glb
  const containerTypes: ContainerType[] = [
    'crate_wood',
    'crate_military',
    'crate_elite',
    'crate_medical',
    'crate_component',
    'crate_secret',
    'crate_red',
    'barrel',
    'airdrop',
    'chest',
    'loot_bag',
  ];
  for (const ct of containerTypes) {
    if (ct === 'barrel') {
      for (let v = 0; v < 4; v++) {
        const cg = createContainerMesh(ct, bank, v);
        cg.name = `barrel_v${v}`;
        nameUserDataPivots(cg);
        stripMeshTexturesPreserveNames(cg);
        await exportGlb(cg, path.join(MODELS_DIR, 'containers', `barrel_v${v}.glb`));
        glbCount++;
      }
    } else {
      const cg = createContainerMesh(ct, bank, 0);
      cg.name = ct;
      nameUserDataPivots(cg);
      stripMeshTexturesPreserveNames(cg);
      await exportGlb(cg, path.join(MODELS_DIR, 'containers', `${ct}.glb`));
      glbCount++;
    }
  }

  // 4. Vehicles & Helicopter -> models/vehicles/*.glb
  for (const vt of ['car', 'boat'] as const) {
    const vg = createVehicleMesh(vt, bank);
    vg.name = vt;
    nameUserDataPivots(vg);
    stripMeshTexturesPreserveNames(vg);
    await exportGlb(vg, path.join(MODELS_DIR, 'vehicles', `${vt}.glb`));
    glbCount++;
  }
  const heli = createHelicopterMesh(bank);
  heli.name = 'helicopter';
  nameUserDataPivots(heli);
  stripMeshTexturesPreserveNames(heli);
  await exportGlb(heli, path.join(MODELS_DIR, 'vehicles', 'helicopter.glb'));
  glbCount++;

  // 5. Animals & Procedural NPC Variants -> models/animals/*.glb & models/characters/*.glb
  const animals: NpcType[] = ['deer', 'boar', 'wolf', 'bear'];
  for (const ak of animals) {
    const ag = createCharacterMesh(ak, bank);
    ag.name = ak;
    stripMeshTexturesPreserveNames(ag);
    await exportGlb(ag, path.join(MODELS_DIR, 'animals', `${ak}.glb`));
    glbCount++;
  }

  const humanNpcs: ('player' | NpcType)[] = ['guard', 'patrol', 'scientist', 'heavy_scientist', 'trader', 'boss'];
  for (const hk of humanNpcs) {
    const hg = createCharacterMesh(hk, bank);
    hg.name = `npc_${hk}`;
    stripMeshTexturesPreserveNames(hg);
    await exportGlb(hg, path.join(MODELS_DIR, 'characters', `npc_${hk}.glb`));
    glbCount++;
  }

  // 6. Resource Nodes -> models/environment/*.glb
  const resRenderer = new ResourceNodeRenderer(bank);
  const resMeshes: [string, THREE.BufferGeometry, THREE.Material][] = [
    ['tree_trunk_lod0', (resRenderer as any).treeTrunkGeo0, bank.bark],
    ['tree_canopy_lod0', (resRenderer as any).treeCanopyGeo0, bank.foliage],
    ['tree_trunk_lod1', (resRenderer as any).treeTrunkGeo1, bank.bark],
    ['tree_canopy_lod1', (resRenderer as any).treeCanopyGeo1, bank.foliage],
    ['boulder_lod0', (resRenderer as any).boulderGeo0, bank.rock],
    ['boulder_lod1', (resRenderer as any).boulderGeo1, bank.rock],
    ['ore_vein', (resRenderer as any).veinGeo0, bank.metalOre],
    ['hemp_bush', (resRenderer as any).hempGeo0, bank.hempLeaf],
  ];
  for (const [name, geo, mat] of resMeshes) {
    const m = new THREE.Mesh(geo, mat);
    m.name = name;
    await exportGlb(m, path.join(MODELS_DIR, 'environment', `${name}.glb`));
    glbCount++;
  }

  // 7. All 23 Monuments + 2 Bridges -> models/monuments/*.glb + data/monument_instances.json
  const monScene = new THREE.Scene();
  const monWorld = buildWorldMonuments(monScene, bank, []);
  const monumentInstances: any[] = [];

  for (const ch of monWorld.chunks) {
    // Export centered around (ch.x, 0, ch.z) so scenes instantiate cleanly at local origin,
    // OR keep world Y intact while shifting X/Z by -ch.x / -ch.z.
    const exportGroup = new THREE.Group();
    exportGroup.name = ch.id;
    const childrenCopy = [...ch.group.children];
    for (const child of childrenCopy) {
      exportGroup.add(child);
    }
    // Check world offsets of vertices/positions inside monument chunks:
    // Monuments in monuments.ts place meshes directly at world coordinates (ch.x + dx, y, ch.z + dz)!
    // So shifting exportGroup by (-ch.x, 0, -ch.z) puts the monument cleanly around (0, y, 0) in its GLB!
    exportGroup.position.set(-ch.x, 0, -ch.z);
    exportGroup.updateMatrixWorld(true);
    stripMeshTexturesPreserveNames(exportGroup);

    const bytes = await exportGlb(exportGroup, path.join(MODELS_DIR, 'monuments', `${ch.id}.glb`));
    glbCount++;

    monumentInstances.push({
      id: ch.id,
      x: ch.x,
      z: ch.z,
      radius: ch.radius,
      alwaysShowDist: ch.alwaysShowDist ?? 0,
      glbBytes: bytes,
      colliders: ch.colliders.map((b) => ({
        min: [b.min.x, b.min.y, b.min.z],
        max: [b.max.x, b.max.y, b.max.z],
      })),
      obbs: ch.obbs,
      floors: ch.floors,
      lights: ch.lights.map((l) => ({
        x: l.position.x,
        y: l.position.y,
        z: l.position.z,
        color: `#${l.color.getHexString()}`,
        intensity: l.intensity,
        distance: l.distance,
      })),
    });
  }

  writeJson(path.join(DATA_DIR, 'monument_instances.json'), monumentInstances);
  monWorld.dispose();

  console.log(`[GLB] Exported ${glbCount} 3D GLB models (weapons, structures, containers, vehicles, animals, NPCs, environment, monuments).`);
}

async function main() {
  const t0 = Date.now();
  ensureDir(DATA_DIR);
  ensureDir(MODELS_DIR);

  exportJsonDataTables();
  consolidateSqliteDbs();

  const pbrAlreadyBaked =
    !process.argv.includes('--force-pbr') &&
    fs.existsSync(path.join(DATA_DIR, 'materials.json')) &&
    fs.existsSync(path.join(TEX_PBR_DIR, 'water_normal.png'));

  const bank = createMaterialBank(4, pbrAlreadyBaked ? 'low' : 'medium');
  exportPbrMaterialBank(bank, pbrAlreadyBaked);
  await exportAll3DModels(bank);
  bank.dispose();

  const sec = ((Date.now() - t0) / 1000).toFixed(2);
  console.log(`[DONE] Full asset & data export completed in ${sec}s.`);
}

main().catch((err) => {
  console.error('[EXPORT FAILED]', err);
  process.exit(1);
});
