// The 3D view of the N4E (Components/Deck3D.razor). Razor owns the state and the accessible buttons; this module
// draws it with three.js. It renders only when something changes, never in a permanent loop.
import {
  ACESFilmicToneMapping, Box3, CanvasTexture, Color, DirectionalLight, MathUtils, Mesh, MeshBasicMaterial, PCFShadowMap,
  PerspectiveCamera, PlaneGeometry, PMREMGenerator, Raycaster, Scene, ShadowMaterial, Spherical, SRGBColorSpace,
  TextureLoader, Vector2, Vector3, WebGLRenderer,
} from '../lib/three/three.module.js';
import { GLTFLoader } from '../lib/three/GLTFLoader.js';
import { OrbitControls } from '../lib/three/OrbitControls.js';
import { RoomEnvironment } from '../lib/three/RoomEnvironment.js';

const MODEL_URL = new URL('../models/n4e.glb', import.meta.url).href;

// The nodes under the root of the model are in centimetres; the scene is in metres.
const KEY_TRAVEL = 0.13;
const KNOB_TRAVEL = 0.09;
const UNPLUGGED = 2.6;
const TURN_PER_CLICK = MathUtils.degToRad(10);
const PRESS_SECONDS = 0.02;
const RETURN_SECONDS = 0.04;
const TURN_SECONDS = 0.035;
const CABLE_SECONDS = 0.12;
const MIN_PRESS_MS = 90;
const CAMERA_MS = 650;
const SCREEN_SCALE = 2;
const MAX_PICTURES = 40;

// Direction from the model to the camera. The panel leans back, so the front view looks down at it.
const SIDES = {
  front: new Vector3(-0.09, 0.66, 0.9),
  ports: new Vector3(-0.16, 0.5, -1),
};

export async function mount(root) {
  const view = new DeckModel(root);
  try {
    await view.load();
  } catch (error) {
    view.dispose();
    throw error;
  }
  return view;
}

const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
const darkScheme = matchMedia('(prefers-color-scheme: dark)');

class DeckModel {
  constructor(root) {
    this.root = root;
    this.holder = root.querySelector('.deck3d-canvas');
    this.controls = new Map();
    this.screens = new Map();
    this.pictures = new Map();
    this.state = { screens: [], lit: [], held: [], motion: {}, link: 'Unknown' };
    this.side = 'front';
    this.visible = true;
    this.frame = 0;
    this.last = 0;
    this.cleanups = [];

    this.renderer = new WebGLRenderer({ antialias: true, alpha: true });
    this.renderer.toneMapping = ACESFilmicToneMapping;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = PCFShadowMap;
    this.canvas = this.renderer.domElement;
    this.holder.append(this.canvas);

    this.scene = new Scene();
    this.camera = new PerspectiveCamera(26, 1, 0.02, 5);
    this.addLights();

    this.orbit = new OrbitControls(this.camera, this.canvas);
    this.orbit.enablePan = false;
    this.orbit.enableZoom = false;
    this.orbit.dampingFactor = 0.12;
    this.orbit.minDistance = 0.12;
    this.orbit.maxDistance = 0.9;
    this.orbit.maxPolarAngle = MathUtils.degToRad(88);
    // Vertical swipes still scroll the page on a touch screen.
    this.canvas.style.touchAction = 'pan-y';
  }

  addLights() {
    this.light = new DirectionalLight(0xffffff, 1.3);
    this.light.position.set(-0.18, 0.42, 0.2);
    this.light.castShadow = true;
    this.light.shadow.mapSize.set(1024, 1024);
    this.light.shadow.radius = 6;
    this.light.shadow.normalBias = 0.0006;
    Object.assign(this.light.shadow.camera, { left: -0.16, right: 0.16, top: 0.16, bottom: -0.16, near: 0.1, far: 0.9 });
    // Light from behind keeps the ports readable and separates the black body from the background.
    const rim = new DirectionalLight(0xcfdcff, 1.4);
    rim.position.set(0.2, 0.25, -0.35);
    this.ground = new Mesh(new PlaneGeometry(2, 2), new ShadowMaterial({ opacity: 0.35 }));
    this.ground.rotation.x = -Math.PI / 2;
    this.ground.receiveShadow = true;
    this.scene.add(this.light, rim, this.ground);
    this.scene.environmentIntensity = 0.38;
    this.buildEnvironment();
  }

  buildEnvironment() {
    const generator = new PMREMGenerator(this.renderer);
    const room = new RoomEnvironment();
    this.environment = generator.fromScene(room, 0.04);
    this.scene.environment = this.environment.texture;
    room.dispose();
    generator.dispose();
  }

  async load() {
    const loader = new GLTFLoader();
    // By default the loader reads embedded images with fetch(blob:), which the CSP forbids. As <img> they are allowed.
    loader.register((parser) => {
      parser.textureLoader = new TextureLoader(parser.options.manager);
      return { name: 'ren4-embedded-images' };
    });
    const { scene } = await loader.loadAsync(MODEL_URL);
    this.model = scene;
    scene.traverse((node) => {
      if (!node.isMesh) return;
      const shows = node.name.startsWith('KeyGlass') || node.name.includes('Screen');
      node.castShadow = !shows;
      node.receiveShadow = !shows;
    });
    this.scene.add(scene);
    this.scene.updateMatrixWorld(true);
    this.findControls();
    this.findPorts();
    this.measure();
    this.listen();
    this.applyColors();
    this.resize();
  }

  node(name) {
    const node = this.model.getObjectByName(name);
    if (!node) throw new Error(`Falta «${name}» en el modelo 3D.`);
    return node;
  }

  findControls() {
    const panel = this.node('Panel');
    const add = (id, control) => {
      control.id = id;
      control.button = this.root.querySelector(`[data-control="${id}"]`);
      control.depth = 0;
      control.angle = 0;
      control.pressUntil = 0;
      this.controls.set(id, control);
    };
    const highlight = (mesh) => (mesh.material = mesh.material.clone());

    for (let row = 1; row <= 2; row++) {
      for (let column = 1; column <= 5; column++) {
        const name = `${row}_${column}`;
        const node = this.node(`Key_${name}`);
        const id = `keys/${row},${column}`;
        add(id, {
          node, travel: KEY_TRAVEL, rest: node.position.y, glow: highlight(this.node(`KeyCap_${name}`)),
          parts: [node, this.node(`KeyScreen_${name}`)], box: [[-0.95, 0.2, -0.98], [0.95, 0.2, 0.98]], origin: node,
        });
        this.addScreen(id, this.node(`KeyScreen_${name}`));
      }
    }
    for (let n = 1; n <= 4; n++) {
      const knob = this.node(`Knob_${n}`);
      add(`knobs/${n}`, {
        node: knob, travel: KNOB_TRAVEL, rest: knob.position.y, glow: highlight(this.node(`KnobCollar_${n}`)),
        parts: [knob, this.node(`KnobCollar_${n}`)], box: [[-0.72, 0, -0.72], [0.72, 1.44, 0.72]], origin: this.node(`KnobCollar_${n}`),
      });
      const zone = this.node(`ZoneScreen_${n}`);
      add(`strip/zones/${n}`, { parts: [zone], box: [[-1.32, 0, -0.83], [1.32, 0, 0.83]], origin: zone });
      this.addScreen(`strip/zones/${n}`, zone);
    }

    this.owners = new Map();
    for (const control of this.controls.values()) {
      for (const part of control.parts) part.traverse((node) => this.owners.set(node, control));
    }
    this.panelNormal = new Vector3(0, 1, 0).transformDirection(panel.matrixWorld);
  }

  addScreen(id, mesh) {
    const canvas = document.createElement('canvas');
    const texture = new CanvasTexture(canvas);
    texture.colorSpace = SRGBColorSpace;
    texture.flipY = false;
    texture.anisotropy = this.renderer.capabilities.getMaxAnisotropy();
    // The pixels already have their final colour: neither lights nor tone mapping should touch them.
    mesh.material = new MeshBasicMaterial({ map: texture, toneMapped: false });
    this.screens.set(id, { canvas, texture, mesh, key: '' });
  }

  findPorts() {
    this.cable = this.node('Cable_PD');
    this.cable.userData.rest = this.cable.position.z;
    this.cable.visible = false;
    this.cableOut = 1;
    this.pdMarks = ['Mark_PD', 'Label_PD'].map((name) => {
      const mesh = this.node(name);
      mesh.material = mesh.material.clone();
      return mesh.material;
    });
    this.printColor = this.pdMarks[0].color.clone();
    this.tags = [...this.root.querySelectorAll('.port-tag')].map((tag) => ({ tag, node: this.node(tag.dataset.port) }));
    this.portParts = new Set();
    for (const name of ['Port_PD', 'Port_USB3_C', 'Port_USB3_A1', 'Port_USB3_A2', 'Cable_PD']) {
      this.node(name).traverse((node) => this.portParts.add(node));
    }
  }

  // Points that must fit in each view: the corners of every part, or the rear edge with the plug.
  measure() {
    const corners = (box) => [0, 1, 2, 3, 4, 5, 6, 7].map((i) => new Vector3(
      i & 1 ? box.max.x : box.min.x, i & 2 ? box.max.y : box.min.y, i & 4 ? box.max.z : box.min.z));
    const whole = [];
    this.model.traverse((node) => {
      if (!node.isMesh || this.portParts.has(node)) return;
      node.geometry.computeBoundingBox();
      whole.push(...corners(node.geometry.boundingBox).map((point) => point.applyMatrix4(node.matrixWorld)));
    });
    const rear = new Box3();
    for (const name of ['Port_PD', 'Port_USB3_C']) rear.expandByPoint(this.node(name).getWorldPosition(new Vector3()));
    rear.min.add(new Vector3(-0.028, -0.008, -0.03));
    rear.max.add(new Vector3(0.028, 0.02, 0.012));
    this.fitPoints = { front: whole, ports: corners(rear) };
  }

  // ---- input ----

  listen() {
    const on = (target, type, handler, options) => {
      target.addEventListener(type, handler, options);
      this.cleanups.push(() => target.removeEventListener(type, handler, options));
    };
    this.orbit.addEventListener('change', () => this.invalidate());
    this.orbit.addEventListener('start', () => {
      this.side = null;
      this.flight = null;
    });
    // A plain wheel scrolls the page. Pinching a trackpad arrives as Ctrl + wheel.
    on(this.canvas, 'wheel', (event) => (this.orbit.enableZoom = event.ctrlKey || event.metaKey), { capture: true });

    let down = null;
    // A click with Control is the right click of a Mac: it opens the menu instead.
    on(this.canvas, 'pointerdown', (event) => (down = event.isPrimary && event.button === 0 && !event.ctrlKey ? event : null));
    on(this.canvas, 'pointercancel', () => (down = null));
    on(this.canvas, 'pointerup', (event) => {
      const start = down;
      down = null;
      if (!start || Math.hypot(event.clientX - start.clientX, event.clientY - start.clientY) > 5) return;
      const hit = this.pick(event);
      if (hit === 'ports') this.look('ports');
      else hit?.button.click();
    });
    on(this.canvas, 'pointermove', (event) => {
      if (event.pointerType !== 'mouse' || event.buttons) return;
      this.pointer = event;
      this.invalidate();
    });
    on(this.canvas, 'pointerleave', () => {
      this.pointer = null;
      this.hover(null);
    });
    // Reaching a control with the keyboard while looking at the back would leave the focus out of sight.
    on(this.root, 'focusin', (event) => {
      if (event.target.matches('.hit') && this.isAway()) this.look('front');
    });

    on(this.canvas, 'webglcontextrestored', () => {
      this.buildEnvironment();
      this.invalidate();
    });
    on(darkScheme, 'change', () => this.applyColors());
    on(window, 'ren4-theme', () => this.applyColors());
    on(document, 'visibilitychange', () => this.wake());
    on(reducedMotion, 'change', () => this.wake());

    // For controls.js: what is under a point of the window, and what a drag marks.
    this.root.ren4Pick = (clientX, clientY) => {
      const hit = this.pick({ clientX, clientY });
      return hit && hit !== 'ports' ? hit.id : null;
    };
    this.root.ren4Mark = (marks) => this.mark(marks);
    this.cleanups.push(() => {
      delete this.root.ren4Pick;
      delete this.root.ren4Mark;
    });

    const resizes = new ResizeObserver(() => this.resize());
    resizes.observe(this.holder);
    const sight = new IntersectionObserver(([entry]) => {
      this.visible = entry.isIntersecting;
      this.wake();
    });
    sight.observe(this.holder);
    this.cleanups.push(() => resizes.disconnect(), () => sight.disconnect());
  }

  pick(event) {
    const area = this.canvas.getBoundingClientRect();
    const point = new Vector2((event.clientX - area.left) / area.width * 2 - 1, 1 - (event.clientY - area.top) / area.height * 2);
    this.raycaster ??= new Raycaster();
    this.raycaster.setFromCamera(point, this.camera);
    const hit = this.raycaster.intersectObject(this.model, true).find(({ object }) => object.visible)?.object;
    if (!hit) return null;
    return this.portParts.has(hit) ? 'ports' : this.owners.get(hit) ?? null;
  }

  hover(target) {
    if (this.hovered === target) return;
    this.hovered = target;
    this.canvas.style.cursor = target ? 'pointer' : 'grab';
    this.canvas.title = target === 'ports' ? 'Ver los puertos' : target?.button.getAttribute('aria-label') ?? '';
    this.highlight();
  }

  mark(marks) {
    this.marks = null;
    if (marks) {
      this.pointer = null;
      this.hover(null);
      this.marks = new Map();
      for (const [kind, ids] of [['source', marks.source], ['target', marks.target], ['swap', marks.swapBack]]) {
        for (const id of ids) this.marks.set(id, kind);
      }
    }
    this.highlight();
  }

  // ---- state from Razor ----

  update(json) {
    const first = !this.updated;
    const before = this.state;
    const state = JSON.parse(json);
    state.motion ??= {};
    this.state = state;
    this.updated = true;

    for (const spec of state.screens) this.paintIfChanged(spec);
    this.tidyPictures();

    const now = performance.now();
    for (const control of this.controls.values()) {
      const motion = state.motion[control.id];
      const presses = motion?.presses ?? 0;
      // A quick tap can start and end between two updates: the count still tells that it happened.
      if (!first && presses > (before.motion[control.id]?.presses ?? 0)) control.pressUntil = now + MIN_PRESS_MS;
      control.held = state.held.includes(control.id);
      control.turn = -(motion?.turned ?? 0) * TURN_PER_CLICK;
      if (first) control.angle = control.turn;
    }
    if (first) this.cableOut = state.link === 'Connected' ? 0 : 1;
    this.highlight();
  }

  applyColors() {
    const style = getComputedStyle(this.root);
    const read = (name) => style.getPropertyValue(name).trim();
    this.colors = {
      selected: read('--deck-selected'), lit: read('--lit'), ok: read('--deck-ok'), off: read('--deck-off'),
      target: read('--deck-selected'), swap: read('--deck-warn'), source: '#8a93a8',
    };
    this.ground.material.opacity = darkScheme.matches ? 0.5 : 0.28;
    this.highlight();
  }

  highlight() {
    const { selected, lit, link } = this.state;
    for (const control of this.controls.values()) {
      const mark = this.marks?.get(control.id);
      // During a drag only what it marks stands out: the selection has the colour of the destination.
      const color = mark ? this.colors[mark]
        : lit.includes(control.id) ? this.colors.lit
        : selected === control.id && !this.marks ? this.colors.selected
        : null;
      if (control.glow) {
        const material = control.glow;
        material.emissive.set(color ?? '#ffffff');
        // Tone mapping is for the light of the scene: it would wash out a colour that has to match the page.
        material.toneMapped = !color;
        material.emissiveIntensity = color ? 1 : this.hovered === control ? 0.12 : 0;
      } else if (control.frame !== (color ?? (this.hovered === control ? '#8a93a8' : null))) {
        control.frame = color ?? (this.hovered === control ? '#8a93a8' : null);
        this.paint(control.id);
      }
    }
    const mark = link === 'Connected' ? this.colors.ok : link === 'Disconnected' ? this.colors.off : null;
    for (const material of this.pdMarks) {
      material.color.copy(mark ? new Color(0) : this.printColor);
      material.emissive.set(mark ?? 0);
    }
    this.invalidate();
  }

  // ---- screens ----

  isShown(url) {
    for (const screen of this.screens.values()) if (screen.spec?.image === url || screen.shown?.image === url) return true;
    return false;
  }

  // The pictures of other pages wait here, still, so going back to a page does not load them again.
  tidyPictures() {
    for (const [url, picture] of this.pictures) {
      const shown = this.isShown(url);
      if (!shown && this.pictures.size > MAX_PICTURES) {
        picture.dispose();
        this.pictures.delete(url);
      } else {
        picture.setActive(shown && this.isAwake());
      }
    }
  }

  paintIfChanged(spec) {
    const screen = this.screens.get(spec.id);
    if (!screen) return;
    const key = JSON.stringify(spec);
    if (screen.key === key) return;
    screen.key = key;
    screen.spec = spec;
    const url = spec.image;
    if (url) {
      const picture = this.pictures.get(url) ?? new Picture(url, () => {
        for (const [id, other] of this.screens) if (other.spec?.image === url || other.shown?.image === url) this.paint(id);
        this.tidyPictures();
      });
      // Last in the map is the most recent one.
      this.pictures.delete(url);
      this.pictures.set(url, picture);
    }
    this.paint(spec.id);
  }

  paint(id) {
    const screen = this.screens.get(id);
    if (!screen?.spec) return;
    // Until the new picture is ready the screen keeps what it had: a page change never shows keys without their icon.
    const picture = this.pictures.get(screen.spec.image);
    if (!screen.shown || !picture || picture.settled) screen.shown = screen.spec;
    const spec = screen.shown;
    const { canvas, texture } = screen;
    const [width, height] = [spec.width * SCREEN_SCALE, spec.height * SCREEN_SCALE];
    if (canvas.width !== width || canvas.height !== height) {
      [canvas.width, canvas.height] = [width, height];
      texture.dispose();
    }
    drawScreen(canvas.getContext('2d'), spec, this.pictures.get(spec.image)?.image, this.controls.get(id).frame);
    texture.needsUpdate = true;
    this.invalidate();
  }

  // ---- camera ----

  look(side) {
    const target = this.framing(side);
    this.side = side;
    if (reducedMotion.matches || !this.updated) {
      this.flight = null;
      this.place(target);
    } else {
      const from = { center: this.orbit.target.clone(), orbit: new Spherical().setFromVector3(this.camera.position.clone().sub(this.orbit.target)) };
      // Turn the short way round.
      const turn = MathUtils.euclideanModulo(target.orbit.theta - from.orbit.theta + Math.PI, 2 * Math.PI) - Math.PI;
      target.orbit.theta = from.orbit.theta + turn;
      this.flight = { from, target, start: performance.now() };
    }
    this.invalidate();
  }

  place({ center, orbit }) {
    this.orbit.target.copy(center);
    this.camera.position.setFromSpherical(orbit).add(center);
    this.orbit.update();
  }

  // Distance and centre that make the points of a view fill the canvas.
  framing(side) {
    const points = this.fitPoints[side];
    const back = SIDES[side].clone().normalize();
    const right = new Vector3(0, 1, 0).cross(back).normalize();
    const up = back.clone().cross(right);
    const tanY = Math.tan(MathUtils.degToRad(this.camera.fov / 2));
    const tanX = tanY * this.camera.aspect;
    const center = new Box3().setFromPoints(points).getCenter(new Vector3());
    const offset = new Vector3();
    let distance = 0;
    for (let round = 0; round < 6; round++) {
      const local = points.map((point) => {
        offset.copy(point).sub(center);
        return [offset.dot(right), offset.dot(up), offset.dot(back)];
      });
      distance = Math.max(...local.map(([x, y, z]) => z + Math.max(Math.abs(x) / tanX, Math.abs(y) / tanY))) * 1.06;
      const middle = (axis) => {
        const seen = local.map((point) => point[axis] / (distance - point[2]));
        return (Math.max(...seen) + Math.min(...seen)) / 2 * distance;
      };
      center.addScaledVector(right, middle(0)).addScaledVector(up, middle(1));
    }
    return { center, orbit: new Spherical().setFromVector3(back.multiplyScalar(distance)) };
  }

  resize() {
    const { clientWidth: width, clientHeight: height } = this.holder;
    if (!width || !height) return;
    this.renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
    this.renderer.setSize(width, height);
    this.camera.aspect = width / height;
    this.camera.updateProjectionMatrix();
    if (this.side) {
      this.flight = null;
      this.place(this.framing(this.side));
    }
    // Changing the size clears the canvas, so wait for no frame.
    this.render(performance.now());
  }

  isAway() {
    return this.camera.position.clone().sub(this.orbit.target).dot(this.panelNormal) < 0;
  }

  // ---- frames ----

  isAwake() {
    return this.visible && !document.hidden && !this.disposed;
  }

  wake() {
    this.tidyPictures();
    this.invalidate();
  }

  invalidate() {
    if (!this.frame && this.isAwake()) this.frame = requestAnimationFrame((now) => {
      this.frame = 0;
      this.render(now);
    });
  }

  render(now) {
    if (this.disposed) return;
    const seconds = Math.min((now - this.last) / 1000, 0.05);
    this.last = now;
    let busy = this.fly(now);
    this.orbit.enableDamping = !reducedMotion.matches && !this.flight;
    busy = this.orbit.update() || busy;
    busy = this.move(now, seconds) || busy;
    this.renderer.render(this.scene, this.camera);
    if (this.pointer) {
      this.hover(this.pick(this.pointer));
      this.pointer = null;
    }
    this.layOut();
    if (busy) this.invalidate();
  }

  fly(now) {
    if (!this.flight) return false;
    const { from, target, start } = this.flight;
    const t = MathUtils.clamp((now - start) / CAMERA_MS, 0, 1);
    const eased = t * t * (3 - 2 * t);
    this.place({
      center: from.center.clone().lerp(target.center, eased),
      orbit: new Spherical(
        MathUtils.lerp(from.orbit.radius, target.orbit.radius, eased),
        MathUtils.lerp(from.orbit.phi, target.orbit.phi, eased),
        MathUtils.lerp(from.orbit.theta, target.orbit.theta, eased)),
    });
    if (t === 1) this.flight = null;
    return true;
  }

  // Moves keys, knobs and the cable towards where the device says they are. Returns true while something is moving.
  move(now, seconds) {
    const still = reducedMotion.matches;
    let busy = false;
    const approach = (value, target, time, epsilon) => {
      if (value === target) return target;
      const next = still ? target : target + (value - target) * Math.exp(-seconds / time);
      if (Math.abs(next - target) < epsilon) return target;
      busy = true;
      return next;
    };
    for (const control of this.controls.values()) {
      if (!control.node) continue;
      const pulse = now < control.pressUntil;
      const pressed = control.held || pulse;
      busy ||= pulse;
      control.depth = approach(control.depth, pressed ? 1 : 0, pressed ? PRESS_SECONDS : RETURN_SECONDS, 0.005);
      control.angle = approach(control.angle, control.turn ?? 0, TURN_SECONDS, 0.002);
      control.node.position.y = control.rest - control.depth * control.travel;
      control.node.rotation.y = control.angle;
    }
    this.cable.visible = this.state.link !== 'Unknown';
    this.cableOut = approach(this.cableOut, this.state.link === 'Connected' ? 0 : 1, CABLE_SECONDS, 0.002);
    this.cable.position.z = this.cable.userData.rest - this.cableOut * UNPLUGGED;
    return busy;
  }

  // Keeps each button over its control, so the focus ring and the badges follow the model.
  layOut() {
    const { clientWidth: width, clientHeight: height } = this.holder;
    const point = new Vector3();
    const project = (x, y, z, matrix) => {
      point.set(x, y, z).applyMatrix4(matrix).project(this.camera);
      return [(point.x + 1) / 2 * width, (1 - point.y) / 2 * height];
    };
    const away = this.isAway();
    this.root.classList.toggle('away', away);
    for (const { button, box: [low, high], origin } of this.controls.values()) {
      if (!button) continue;
      const seen = [];
      for (const x of [low[0], high[0]]) for (const y of [low[1], high[1]]) for (const z of [low[2], high[2]]) {
        seen.push(project(x, y, z, origin.matrixWorld));
      }
      const [xs, ys] = [seen.map((p) => p[0]), seen.map((p) => p[1])];
      const [left, top] = [Math.min(...xs), Math.min(...ys)];
      button.style.transform = `translate(${left.toFixed(1)}px, ${top.toFixed(1)}px)`;
      button.style.width = `${(Math.max(...xs) - left).toFixed(1)}px`;
      button.style.height = `${(Math.max(...ys) - top).toFixed(1)}px`;
    }
    const behind = this.camera.position.z < this.orbit.target.z && !this.flight;
    for (const { tag, node } of this.tags) {
      const [x, y] = project(0, 0.85, 1.5, node.matrixWorld);
      tag.classList.toggle('shown', behind);
      tag.style.transform = `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px) translate(-50%, -100%)`;
    }
  }

  dispose() {
    this.disposed = true;
    cancelAnimationFrame(this.frame);
    for (const cleanup of this.cleanups) cleanup();
    for (const picture of this.pictures.values()) picture.dispose();
    for (const { texture } of this.screens.values()) texture.dispose();
    this.scene.traverse((node) => {
      node.geometry?.dispose();
      for (const material of [node.material].flat()) {
        material?.map?.dispose();
        material?.dispose();
      }
    });
    this.environment?.dispose();
    this.orbit.dispose();
    this.renderer.dispose();
    // Browsers allow few contexts at once: give this one back now instead of when it is collected.
    this.renderer.forceContextLoss();
    this.canvas.remove();
  }
}

// Same drawing as Components/TileSvg.razor, on a canvas.
function drawScreen(ctx, spec, image, frame) {
  const { width, height } = spec;
  ctx.setTransform(SCREEN_SCALE, 0, 0, SCREEN_SCALE, 0, 0);
  ctx.fillStyle = spec.from;
  if (spec.to) {
    ctx.fillStyle = ctx.createLinearGradient(0, 0, 0, height);
    ctx.fillStyle.addColorStop(0, spec.from);
    ctx.fillStyle.addColorStop(1, spec.to);
  }
  ctx.fillRect(0, 0, width, height);

  if (image) {
    const w = image.displayWidth ?? image.width;
    const h = image.displayHeight ?? image.height;
    const scale = (spec.cover ? Math.max : Math.min)(width / w, height / h);
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(image, (width - w * scale) / 2, (height - h * scale) / 2, w * scale, h * scale);
  } else if (spec.symbolPath && !spec.image) {
    ctx.save();
    ctx.translate(32, 0);
    ctx.strokeStyle = spec.symbolColor;
    ctx.lineWidth = 5;
    ctx.lineCap = ctx.lineJoin = 'round';
    ctx.stroke(new Path2D(spec.symbolPath));
    ctx.restore();
  }

  ctx.textAlign = 'center';
  ctx.fillStyle = spec.titleColor;
  ctx.font = `700 ${spec.titleSize}px -apple-system, system-ui, sans-serif`;
  for (const line of spec.title) ctx.fillText(line.text, width / 2, line.y);

  if (spec.empty) {
    ctx.strokeStyle = '#6f7a90';
    ctx.lineWidth = 3;
    ctx.stroke(new Path2D(`M${width / 2 - 10} ${height / 2}h20M${width / 2} ${height / 2 - 10}v20`));
  }
  if (frame) {
    ctx.strokeStyle = frame;
    ctx.lineWidth = 8;
    ctx.strokeRect(4, 4, width - 8, height - 8);
  }
}

// An icon, animated when the browser can decode its frames. Otherwise it stays on the first one.
class Picture {
  constructor(url, onFrame) {
    this.onFrame = onFrame;
    this.active = false;
    this.index = 0;
    this.loops = 0;
    this.settled = false;
    this.load(url).catch(() => { /* The key shows its background and title, as when an icon is missing. */ }).then(() => {
      if (this.settled || this.disposed) return;
      this.settled = true;
      this.onFrame();
    });
  }

  async load(url) {
    const response = await fetch(url);
    if (!response.ok) return;
    const blob = await response.blob();
    this.show(await createImageBitmap(blob));
    if (!('ImageDecoder' in window) || !await ImageDecoder.isTypeSupported(blob.type)) return;
    const decoder = new ImageDecoder({ data: await blob.arrayBuffer(), type: blob.type });
    await decoder.tracks.ready;
    await decoder.completed;
    const track = decoder.tracks.selectedTrack;
    if (this.disposed || !track?.animated || track.frameCount < 2) {
      decoder.close();
      return;
    }
    this.decoder = decoder;
    this.track = track;
    this.step();
  }

  show(image) {
    if (this.disposed) {
      image.close();
      return;
    }
    this.image?.close();
    this.image = image;
    this.settled = true;
    this.onFrame();
  }

  setActive(active) {
    this.active = active && !reducedMotion.matches;
    if (this.active) this.step();
  }

  async step() {
    if (!this.active || !this.decoder || this.stepping || this.finished || this.disposed) return;
    this.stepping = true;
    let wait = 100;
    try {
      const { image } = await this.decoder.decode({ frameIndex: this.index });
      // Most browsers slow down frames that claim to last less than 20 ms.
      wait = image.duration >= 20000 ? image.duration / 1000 : 100;
      this.show(image);
      if (++this.index >= this.track.frameCount) {
        this.index = 0;
        this.finished = ++this.loops > this.track.repetitionCount;
      }
    } catch {
      this.finished = true;
    }
    setTimeout(() => {
      this.stepping = false;
      this.step();
    }, wait);
  }

  dispose() {
    this.disposed = true;
    this.image?.close();
    if (this.decoder?.state !== 'closed') this.decoder?.close();
  }
}
