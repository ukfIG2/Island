// Exports the paths of Vadzim's web island (RRH) for the Unity version.
//
// Runs his own navigation code in Node against the real island mesh, exactly as his game builds it in
// the browser (PmoNavigationScope / PmoTransitionStructures / PmoProductionGuestTraffic), and writes what
// Unity needs as plain data: every visible stair, bridge, landing and lift part as a box, and the routes
// his guests walk between the beach and the buildings, all in Unity coordinates.
// Unity coordinates mirror x, as glTFast does when it imports the island model:
// position (x, y, z) -> (-x, y, z), rotation (x, y, z, w) -> (x, -y, -z, w).
//
// Usage: node Tools/WebExport/export-island-paths.mjs <path to the web project> Assets/Resources/Island/island-paths.json
import { readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const [webRoot, outPath] = process.argv.slice(2);
if (!webRoot || !outPath) throw new Error('usage: export-island-paths.mjs <web project> <out.json>');
const require = createRequire(webRoot + '/package.json');
const vite = await import(pathToFileURL(require.resolve('vite')).href);
const server = await vite.createServer({
  root: webRoot, logLevel: 'error', appType: 'custom',
  server: { middlewareMode: true, hmr: false, watch: null },
});
const load = path => server.ssrLoadModule(path);

try {
  const THREE = await load('three');
  const meta = '/src/render/spatialMeta/';
  const { makeTerrainProjector } = await load(meta + 'terrainProjector.ts');
  const { getPublishedPmoRegistry } = await load(meta + 'pmoServiceLayout.ts');
  const { buildPmoNavigationWorld } = await load(meta + 'pmoNavigationWorld.ts');
  const { projectPmoTransitionStructures } = await load(meta + 'pmoTransitionStructures.ts');
  const { designPmoBeachGateway, BEACH_GATEWAY_ID } = await load(meta + 'pmoBeachGatewayDesign.ts');
  const { BRIDGE8_ID } = await load('/src/render/PmoBridge8Architecture.tsx');

  const island = islandMesh(THREE);
  const published = getPublishedPmoRegistry();
  const world = buildPmoNavigationWorld(published.registry, makeTerrainProjector(island), published.authority);
  const structures = projectPmoTransitionStructures(published.registry);

  // Rebuild the scene graph of his components, then read every box's world transform.
  const scene = new THREE.Group();
  const boxes = [], cylinders = [];
  const group = (parent, position = [0, 0, 0], rotation = [0, 0, 0]) => {
    const g = new THREE.Group();
    g.position.fromArray(position);
    g.rotation.set(rotation[0], rotation[1], rotation[2]);
    parent.add(g);
    return g;
  };
  const box = (parent, size, color, position, rotation) => {
    const g = group(parent, position, rotation);
    g.userData = { kind: 'box', size, color };
  };
  const cylinder = (parent, radius, length, color, position, quaternion) => {
    const g = group(parent, position);
    g.quaternion.copy(quaternion);
    g.userData = { kind: 'cylinder', size: [radius * 2, length, radius * 2], color };
  };

  for (const structure of structures) {
    if (structure.sourceId === BEACH_GATEWAY_ID) beachGateway(structure);
    else if (structure.sourceId === BRIDGE8_ID) bridge8(structure);
    else if (structure.kind === 'lift') lift(structure);
    else for (const s of structure.segments)  // PmoTransitionStructures.tsx AuthoredStructure
      box(scene, [s.width, 0.034, s.length], structure.kind === 'stairs' ? '#c6b298' : '#86a695',
        s.center, [s.pitch, s.yaw, 0]);
  }
  for (const landing of world.landingExtensions)   // CertifiedLanding
    if (landing.sourceId !== BEACH_GATEWAY_ID && landing.sourceId !== BRIDGE8_ID)
      for (const s of landing.treads) box(scene, [s.width, 0.034, s.length], '#c6b298', s.center, [0, s.yaw, 0]);
  for (const dock of world.dockExtensions)         // physical docks
    if (dock.structureSourceId !== BEACH_GATEWAY_ID && dock.structureSourceId !== BRIDGE8_ID)
      for (const s of dock.treads)
        box(scene, [s.width, 0.034, s.length], dock.kind === 'stairs' ? '#b9ad85' : '#71998f', s.center, [0, s.yaw, 0]);

  scene.updateMatrixWorld(true);
  const p = new THREE.Vector3(), q = new THREE.Quaternion(), sc = new THREE.Vector3();
  scene.traverse(o => {
    if (!o.userData.kind) return;
    o.matrixWorld.decompose(p, q, sc);
    const entry = { p: unityPoint([p.x, p.y, p.z]), q: [round(q.x), round(-q.y), round(-q.z), round(q.w)],
      s: o.userData.size.map(round), c: o.userData.color };
    (o.userData.kind === 'box' ? boxes : cylinders).push(entry);
  });

  const lifts = structures.filter(s => s.kind === 'lift')
    .map(s => ({ id: s.sourceId, from: unityPoint(s.from), to: unityPoint(s.to) }));

  // Guest routes, planned exactly like PmoProductionGuestTraffic.tsx: his walk areas, steps, bridges and lifts.
  const { makePmoTerrainConnector } = await load(meta + 'pmoNavigationWorld.ts');
  const { readPmoWalkAuthorization, inventoryPmoBuildingSites } = await load(meta + 'pmoWorldBindings.ts');
  const { assessPmoTransitionAccess } = await load(meta + 'pmoTransitionAccess.ts');
  const { adaptCompiledPmoGraph } = await load(meta + 'pmoCompiledGraphAdapter.ts');
  const { auditPmoWalkMotion } = await load(meta + 'pmoWalkMotionAudit.ts');
  const { auditedApproaches } = await load(meta + 'pmoProductionSiteEndpoints.ts');
  const { PmoWavePedestrianTraffic } = await load(meta + 'pmoWavePedestrianTraffic.ts');
  const BEACH = [1.6739, -2.2456, 4.5734];   // PmoProductionGuestTraffic.tsx
  const connector = makePmoTerrainConnector(world.navigationRegistry, makeTerrainProjector(island));
  const adapted = adaptCompiledPmoGraph(world.graph, connector, readPmoWalkAuthorization(world.navigationRegistry),
    structures, assessPmoTransitionAccess(structures, world.graph), world.landingExtensions, world.liftTransit,
    world.dockExtensions);
  const graph = auditPmoWalkMotion(adapted.graph, connector).graph;
  // Which plot each service stands on: Ivan's layout over the island's big plots (the web itself uses plots 1-4
  // and 6). Guests walk to the plot's approach, the walkable point by its edge his own planner finds.
  const PLOTS = { reception: 'building_1', food: 'building_8', drinks: 'building_5', relax: 'building_6',
    oceanView: 'building_7' };
  const PROPS = new Set(['reception', 'relax', 'oceanView']);   // drawn as the web's props rather than its huts
  const sites = inventoryPmoBuildingSites(published.registry);
  const approaches = auditedApproaches(graph, BEACH, sites);
  const destinations = {}, services = [];
  for (const [need, plot] of Object.entries(PLOTS)) {
    const site = sites.find(s => s.name === plot);
    const approach = site && approaches.get(site.id);
    if (!approach) throw new Error(`${need}: no walkable approach to ${plot}`);
    destinations[need] = approach;
    services.push({ need, center: unityPoint(site.anchor), entrance: unityPoint(approach), embedded: PROPS.has(need) });
  }
  // Buildings without wave guests need only their plot, no routes: the Spa (CAM-46) is for VIP visits.
  const QUIET_PLOTS = { spa: 'building_9' };
  for (const [place, plot] of Object.entries(QUIET_PLOTS)) {
    const site = sites.find(s => s.name === plot);
    if (!site) throw new Error(`${place}: no plot ${plot}`);
    const approach = approaches.get(site.id) ?? site.anchor;
    services.push({ need: place, center: unityPoint(site.anchor), entrance: unityPoint(approach), embedded: false });
  }
  const routes = [];
  const plan = (name, from, to) => {
    // A fresh traffic per route: a second guest may not start on top of the first.
    const result = new PmoWavePedestrianTraffic(graph, connector, BEACH, destinations, adapted.physical, world.liftTransit)
      .pedestrians.add({ id: name, from, to });
    if (result.status !== 'READY') throw new Error(`${name}: ${result.status} ${result.reason}`);
    routes.push(polyline(name, result.steps));
  };
  const needs = Object.keys(destinations);
  for (const need of needs) {
    plan('beach>' + need, BEACH, destinations[need]);
    plan(need + '>beach', destinations[need], BEACH);
    for (const other of needs) if (other !== need) plan(need + '>' + other, destinations[need], destinations[other]);
  }

  // The island outline the web's ocean uses (ResortWorld3D.tsx IslandBoundaryCapture, islandWaterBoundary.ts):
  // the island's footprint above y -0.78 on a 512 grid over the 42 x 42 sea, as a signed distance to the coast,
  // packed into two bytes per texel like his texture. Kept in the web's coordinates, as the Ocean shader works.
  const shore = { seaLevel: -0.78, origin: [-21, -21], size: 42, resolution: 512 };
  const { keepLargestLandMass, buildSignedShoreDistances } = await load('/src/render/islandWaterBoundary.ts');
  const coverage = islandFootprint(island, shore);
  const land = keepLargestLandMass(coverage, shore.resolution, shore.resolution);
  const distances = buildSignedShoreDistances(land, shore.resolution, shore.resolution,
    shore.size / (shore.resolution - 1));
  shore.range = shore.size * 0.5;
  const packed = new Uint8Array(land.length * 2);
  for (let i = 0; i < land.length; i++) {
    const value = Math.max(0, Math.min(65535, Math.round((distances[i] / shore.range * 0.5 + 0.5) * 65535)));
    packed[i * 2] = value >>> 8;
    packed[i * 2 + 1] = value & 255;
  }
  const shorePath = outPath.replace(/[^/]*$/, 'island-shore.bytes');
  writeFileSync(shorePath, packed);

  writeFileSync(outPath, JSON.stringify({ source: 'RRH ' + published.authority, boxes, cylinders, lifts,
    beach: unityPoint(BEACH), services, shore, routes }));
  console.log(`wrote ${outPath}: ${boxes.length} boxes, ${cylinders.length} cylinders, ${lifts.length} lifts, ` +
    `${routes.length} routes; ${shorePath}: ${land.reduce((a, v) => a + v, 0)} land texels`);

  // One route as a flat point list; stairs and bridges follow their sampled surface, a lift leg is marked
  // by the index of the point where the guest boards.
  function polyline(name, steps) {
    const points = [], liftLegs = [];
    const add = v => {
      const last = points[points.length - 1];
      if (!last || Math.hypot(v[0] - last[0], v[1] - last[1], v[2] - last[2]) > 1e-4) points.push(v);
    };
    for (const step of steps) {
      add(step.from);
      if (step.kind === 'lift') {
        liftLegs.push({ at: points.length - 1, id: step.helperId });
        add(step.to);
        continue;
      }
      let samples = step.helperId ? adapted.physical.get(step.helperId) : null;
      if (samples && samples.length > 1) {
        const start = samples[0], end = samples[samples.length - 1];
        if (distance(end, step.from) < distance(start, step.from)) samples = [...samples].reverse();
        for (const s of samples) add(s);
      }
      add(step.to);
    }
    return { name, p: points.flatMap(unityPoint), lifts: liftLegs };
  }

  // PmoBeachGateway.tsx: the main arrival stair as stone steps with side cheeks and an edge highlight.
  function beachGateway(stair) {
    const plan = designPmoBeachGateway(stair, world.landingExtensions, world.dockExtensions);
    if (!plan) return;
    plan.stones.filter(s => s.family === 'main').forEach((s, index) => {
      const height = s.baseDepth;
      const pos = [s.center[0], s.top - height / 2, s.center[2]];
      const dx = Math.cos(s.yaw), dz = -Math.sin(s.yaw), cheek = s.width / 2 + 0.010;
      const color = index % 5 === 0 ? '#b4a188' : index % 5 === 2 ? '#ccbaa0' : '#c2b099';
      box(scene, [s.width, height, s.length], color, pos, [0, s.yaw, 0]);
      for (const side of [-1, 1])
        box(scene, [0.025, 0.12, s.length * 1.035], '#817765',
          [pos[0] + dx * cheek * side, s.top - 0.067, pos[2] + dz * cheek * side], [0, s.yaw, 0]);
      box(scene, [s.width * 0.90, 0.012, s.length * 0.85], '#d9cab2', [s.center[0], s.top - 0.006, s.center[2]], [0, s.yaw, 0]);
    });
  }

  // PmoBridge8Architecture.tsx: span with side sills and posts, plus its approach and dock steps.
  function bridge8(structure) {
    structure.segments.forEach((s, i) => {
      const seg = group(scene, s.center, [0, s.yaw, 0]);
      box(seg, [s.width, 0.030, s.length], i % 4 === 0 ? '#b2a792' : '#c2b8a3', [0, 0, 0], [s.pitch, 0, 0]);
      for (const side of [-1, 1]) {
        const rail = group(seg, [side * (s.width / 2 + 0.033), 0, 0]);
        box(rail, [0.026, 0.10, s.length * 1.015], '#817a6a', [0, -0.065, 0], [s.pitch, 0, 0]);
        if (i % 4 === 0) box(rail, [0.023, 0.24, 0.023], '#756f62', [0, 0.105, 0]);
      }
    });
    for (const landing of world.landingExtensions.filter(l => l.sourceId === BRIDGE8_ID))
      landing.treads.forEach((s, i) => {
        const tread = group(scene, [s.center[0], s.top - 0.042, s.center[2]], [0, s.yaw, 0]);
        box(tread, [s.width, 0.084, s.length], i % 4 === 0 ? '#b2a48d' : '#c4b59e');
        for (const side of [-1, 1]) box(tread, [0.024, 0.08, s.length * 1.025], '#817969', [side * (s.width / 2 + 0.017), -0.040, 0]);
      });
    for (const dock of world.dockExtensions.filter(d => d.structureSourceId === BRIDGE8_ID))
      dock.treads.forEach((s, i) => {
        const tread = group(scene, s.center, [0, s.yaw, 0]);
        box(tread, [s.width, 0.034, s.length], i % 5 === 0 ? '#b2a48d' : '#c4b59e');
        for (const side of [-1, 1]) box(tread, [0.023, 0.09, s.length * 1.05], '#817969', [side * (s.width / 2 + 0.016), -0.045, 0]);
      });
  }

  // PmoTransitionStructures.tsx LiftVisual: rail and the two stops; Unity builds the moving cabin.
  function lift(structure) {
    const start = new THREE.Vector3(...structure.from), end = new THREE.Vector3(...structure.to);
    const direction = end.clone().sub(start);
    const turn = new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 1, 0), direction.clone().normalize());
    cylinder(scene, 0.016, direction.length(), '#758a80', start.clone().add(end).multiplyScalar(0.5).toArray(), turn);
    for (const point of [structure.from, structure.to]) box(scene, [0.38, 0.045, 0.38], '#748c81', point);
  }
} finally {
  await server.close();
}

// Which texel centres lie under island terrain above the given height; the same coverage his canvas fill gives.
function islandFootprint(mesh, { seaLevel, origin, size, resolution }) {
  const position = mesh.geometry.getAttribute('position'), index = mesh.geometry.index;
  const m = mesh.matrixWorld.elements;
  const world = v => {
    const x = position.getX(v), y = position.getY(v), z = position.getZ(v);
    return [m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13],
      m[2] * x + m[6] * y + m[10] * z + m[14]];
  };
  const toPixel = (value, o) => (value - o) / size * (resolution - 1);
  const coverage = new Uint8Array(resolution * resolution);
  for (let i = 0; i + 2 < index.count; i += 3) {
    const polygon = clipAboveSea([world(index.getX(i)), world(index.getX(i + 1)), world(index.getX(i + 2))], seaLevel)
      .map(p => [toPixel(p[0], origin[0]), toPixel(p[2], origin[1])]);
    if (polygon.length < 3) continue;
    let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity;
    for (const [x, y] of polygon) { minX = Math.min(minX, x); maxX = Math.max(maxX, x); minY = Math.min(minY, y); maxY = Math.max(maxY, y); }
    for (let py = Math.max(0, Math.floor(minY - 0.5)); py <= Math.min(resolution - 1, Math.ceil(maxY - 0.5)); py++)
      for (let px = Math.max(0, Math.floor(minX - 0.5)); px <= Math.min(resolution - 1, Math.ceil(maxX - 0.5)); px++)
        if (inside(polygon, px + 0.5, py + 0.5)) coverage[py * resolution + px] = 1;
  }
  return coverage;
}

// The polygon is convex (a triangle clipped by a plane): inside when every edge turns the same way.
function inside(polygon, x, y) {
  let sign = 0;
  for (let i = 0; i < polygon.length; i++) {
    const [ax, ay] = polygon[i], [bx, by] = polygon[(i + 1) % polygon.length];
    const cross = (bx - ax) * (y - ay) - (by - ay) * (x - ax);
    if (cross === 0) continue;
    if (sign === 0) sign = Math.sign(cross);
    else if (Math.sign(cross) !== sign) return false;
  }
  return true;
}

// Keep only the part of a triangle at or above the sea plane (as his clipAboveSea).
function clipAboveSea(points, seaLevel) {
  const out = [];
  for (let i = 0; i < points.length; i++) {
    const current = points[i], next = points[(i + 1) % points.length];
    const a = current[1] >= seaLevel, b = next[1] >= seaLevel;
    if (a) out.push(current);
    if (a !== b) {
      const t = (seaLevel - current[1]) / (next[1] - current[1]);
      out.push([current[0] + (next[0] - current[0]) * t, seaLevel, current[2] + (next[2] - current[2]) * t]);
    }
  }
  return out;
}

function round(v) { return Math.round(v * 1e5) / 1e5; }
function distance(a, b) { return Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]); }
function unityPoint(v) { return [round(-v[0]), round(v[1]), round(v[2])]; }

// The island mesh placed like ResortIslandModel.tsx: group scale 8, raised 0.55, the model's own 70° turn.
function islandMesh(THREE) {
  const glb = readFileSync(webRoot + '/public/models/cascade-isle-v2.glb');
  const jsonLength = glb.readUInt32LE(12);
  const gltf = JSON.parse(glb.subarray(20, 20 + jsonLength).toString('utf8'));
  const binStart = 20 + jsonLength + 8;
  const bytes = accessor => {
    const a = gltf.accessors[accessor], view = gltf.bufferViews[a.bufferView];
    const offset = glb.byteOffset + binStart + (view.byteOffset || 0) + (a.byteOffset || 0);
    return { a, buffer: glb.buffer.slice(offset, offset + view.byteLength) };
  };
  const primitive = gltf.meshes[0].primitives[0];
  const position = bytes(primitive.attributes.POSITION), index = bytes(primitive.indices);
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.BufferAttribute(new Float32Array(position.buffer, 0, position.a.count * 3), 3));
  geometry.setIndex(new THREE.BufferAttribute(new Uint32Array(index.buffer, 0, index.a.count), 1));
  const root = new THREE.Group();
  root.scale.setScalar(8);
  root.position.set(0, 0.55, 0);
  const turn = new THREE.Object3D();
  turn.quaternion.fromArray(gltf.nodes[1].rotation);
  const mesh = new THREE.Mesh(geometry);
  root.add(turn);
  turn.add(mesh);
  root.updateMatrixWorld(true);
  return mesh;
}
