import { ACTOR_ROLE, STATE_FLAGS } from './timeline_engine.js';

const MAX_TRAIL_POINTS = 32;
const ROLE_COLORS = ['#33f28c', '#f28c26', '#bf73f2'];

export class ArenaRenderer {
  constructor(canvas2d, canvas3d) {
    this.canvas2d = canvas2d;
    this.ctx = canvas2d.getContext('2d');
    this.canvas3d = canvas3d;
    this.trails = [];
    this.trailCounts = new Int32Array(0);
    this.trailHeads = new Int32Array(0);
    this.three = null;
  }

  initArena(engine) {
    const n = engine.actors.length;
    this.trailCounts = new Int32Array(n);
    this.trailHeads = new Int32Array(n);
    this.trails = new Array(n);
    for (let i = 0; i < n; i++) {
      this.trails[i] = new Float32Array(MAX_TRAIL_POINTS * 2);
      this._pushTrail(i, engine.actors[i].xMilli * 0.001, engine.actors[i].zMilli * 0.001);
    }
    this._initThreeOptional(engine).then(() => this._renderThree(engine));
  }

  recordTick(engine) {
    for (let i = 0; i < engine.actors.length; i++) {
      const a = engine.actors[i];
      this._pushTrail(i, a.xMilli * 0.001, a.zMilli * 0.001);
    }
  }

  _pushTrail(idx, x, z) {
    const buf = this.trails[idx];
    const head = this.trailHeads[idx];
    buf[head * 2] = x;
    buf[head * 2 + 1] = z;
    this.trailHeads[idx] = (head + 1) % MAX_TRAIL_POINTS;
    if (this.trailCounts[idx] < MAX_TRAIL_POINTS) this.trailCounts[idx]++;
  }

  render(engine) {
    if (!engine.scenario) return;
    this._render2D(engine);
    this._renderThree(engine);
  }

  _render2D(engine) {
    const ctx = this.ctx;
    const w = this.canvas2d.width;
    const h = this.canvas2d.height;
    ctx.fillStyle = '#0e131b';
    ctx.fillRect(0, 0, w, h);

    const minX = engine.minXMilli * 0.001;
    const maxX = engine.maxXMilli * 0.001;
    const minZ = engine.minZMilli * 0.001;
    const maxZ = engine.maxZMilli * 0.001;
    const spanX = Math.max(1, maxX - minX);
    const spanZ = Math.max(1, maxZ - minZ);
    const pad = 28;
    const scale = Math.min((w - pad * 2) / spanX, (h - pad * 2) / spanZ);
    const offX = (w - spanX * scale) * 0.5;
    const offY = (h - spanZ * scale) * 0.5;
    const toPxX = (wx) => offX + (wx - minX) * scale;
    const toPxY = (wz) => offY + (maxZ - wz) * scale;

    ctx.strokeStyle = '#364d68';
    ctx.lineWidth = 2;
    ctx.strokeRect(offX, offY, spanX * scale, spanZ * scale);

    for (let i = 0; i < engine.hazards.length; i++) {
      const hz = engine.hazards[i];
      const active = engine.currentTick >= hz.activeFromTick && engine.currentTick <= hz.activeToTick;
      ctx.fillStyle = active ? 'rgba(210,45,45,0.28)' : 'rgba(120,45,45,0.10)';
      ctx.beginPath();
      ctx.arc(toPxX(hz.xMilli * 0.001), toPxY(hz.zMilli * 0.001), (hz.radiusMilli * 0.001) * scale, 0, Math.PI * 2);
      ctx.fill();
    }

    const coreX = toPxX(engine.coreXMilli * 0.001);
    const coreY = toPxY(engine.coreZMilli * 0.001);
    const corePx = Math.max(8, (engine.coreRadiusMilli * 0.001) * scale * (0.7 + 0.3 * engine.integrity01));
    ctx.fillStyle = engine.hashChainValid ? '#19d8f2' : '#f22e40';
    ctx.beginPath();
    ctx.arc(coreX, coreY, corePx, 0, Math.PI * 2);
    ctx.fill();

    for (let i = 0; i < engine.actors.length; i++) {
      const a = engine.actors[i];
      const color = ROLE_COLORS[a.role] || '#ffffff';
      const count = this.trailCounts[i];
      const buf = this.trails[i];
      if (count > 1) {
        ctx.strokeStyle = color;
        ctx.globalAlpha = 0.45;
        ctx.lineWidth = 2;
        ctx.beginPath();
        const start = (this.trailHeads[i] - count + MAX_TRAIL_POINTS) % MAX_TRAIL_POINTS;
        for (let t = 0; t < count; t++) {
          const slot = (start + t) % MAX_TRAIL_POINTS;
          const px = toPxX(buf[slot * 2]);
          const py = toPxY(buf[slot * 2 + 1]);
          if (t === 0) ctx.moveTo(px, py);
          else ctx.lineTo(px, py);
        }
        ctx.stroke();
        ctx.globalAlpha = 1;
      }

      const ax = toPxX(a.xMilli * 0.001);
      const ay = toPxY(a.zMilli * 0.001);
      const ar = Math.max(6, (a.colliderRadiusMilli * 0.001) * scale);
      ctx.fillStyle = color;
      ctx.beginPath();
      if (a.role === ACTOR_ROLE.Investigator) {
        ctx.arc(ax, ay, ar, 0, Math.PI * 2);
      } else {
        ctx.rect(ax - ar, ay - ar, ar * 2, ar * 2);
      }
      ctx.fill();

      if ((a.flags & STATE_FLAGS.Shielded) !== 0) {
        ctx.strokeStyle = '#5eead4';
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(ax, ay, ar + 4, 0, Math.PI * 2);
        ctx.stroke();
      }
      if ((a.flags & STATE_FLAGS.DecoyActive) !== 0) {
        ctx.fillStyle = '#facc15';
        ctx.fillRect(toPxX(a.decoyXMilli * 0.001) - 4, toPxY(a.decoyZMilli * 0.001) - 4, 8, 8);
      }
    }
  }

  async _initThreeOptional(engine) {
    let THREE = globalThis.THREE;
    if (!THREE && typeof window !== 'undefined') {
      try {
        THREE = await import('https://cdn.jsdelivr.net/npm/three@0.169.0/build/three.module.min.js');
        globalThis.THREE = THREE;
      } catch {
        return;
      }
    }
    if (!THREE || !this.canvas3d) return;
    if (!this.three) {
      const renderer = new THREE.WebGLRenderer({ canvas: this.canvas3d, antialias: false, powerPreference: 'low-power' });
      renderer.setSize(this.canvas3d.width, this.canvas3d.height, false);
      const scene = new THREE.Scene();
      scene.background = new THREE.Color(0x0e131b);
      const camera = new THREE.PerspectiveCamera(45, this.canvas3d.width / this.canvas3d.height, 0.1, 100);
      camera.position.set(0, 14, 13);
      camera.lookAt(0, 0, 0);
      const coreMesh = new THREE.Mesh(
        new THREE.SphereGeometry(0.9, 12, 8),
        new THREE.MeshBasicMaterial({ color: 0x19d8f2, wireframe: true })
      );
      scene.add(coreMesh);
      const floor = new THREE.Mesh(
        new THREE.PlaneGeometry(20, 12),
        new THREE.MeshBasicMaterial({ color: 0x16202e, side: THREE.DoubleSide })
      );
      floor.rotation.x = Math.PI * 0.5;
      scene.add(floor);
      this.three = { THREE, renderer, scene, camera, coreMesh, actorMeshes: [] };
    }
    const t = this.three;
    for (let i = 0; i < t.actorMeshes.length; i++) t.scene.remove(t.actorMeshes[i]);
    t.actorMeshes.length = 0;
    const boxGeo = new THREE.BoxGeometry(0.7, 0.9, 0.7);
    const colors = [0x33f28c, 0xf28c26, 0xbf73f2];
    for (let i = 0; i < engine.actors.length; i++) {
      const m = new THREE.Mesh(boxGeo, new THREE.MeshBasicMaterial({ color: colors[engine.actors[i].role] || 0xffffff }));
      t.scene.add(m);
      t.actorMeshes.push(m);
    }
  }

  _renderThree(engine) {
    if (!this.three) return;
    const { coreMesh, actorMeshes, renderer, scene, camera } = this.three;
    coreMesh.material.color.setHex(engine.hashChainValid ? 0x19d8f2 : 0xf22e40);
    const s = 0.7 + 0.5 * engine.integrity01;
    coreMesh.scale.set(s, s, s);
    for (let i = 0; i < engine.actors.length && i < actorMeshes.length; i++) {
      const a = engine.actors[i];
      actorMeshes[i].position.set(a.xMilli * 0.001, 0.45, -a.zMilli * 0.001);
    }
    renderer.render(scene, camera);
  }
}
