// Thin ES-module Three.js WebGL viewport for SaaSFEA (main thread).
// Reads theEngineeringZone CSS custom properties (--ez-*) at runtime for canvas, grid,
// selection, supports, deformed shapes, force/moment diagrams, and reaction arrows.

import * as THREE from "../lib/three/three.module.js";
import { OrbitControls } from "../lib/three/OrbitControls.js";

const viewportInstances = new WeakMap();

const DEFAULT_THEME = {
    bgPrimary: "#0b0f19",
    bgSecondary: "#111827",
    bgElevated: "#1e293b",
    border: "#1e293b",
    gridMajor: "#334155",
    gridMinor: "#1e293b",
    textPrimary: "#f1f5f9",
    textSecondary: "#94a3b8",
    accent: "#3b82f6",
    accentHover: "#2563eb",
    accentCyan: "#06b6d4",
    success: "#22c55e",
    warning: "#f59e0b",
    danger: "#ef4444",
};

let colorParserCtx = null;

function resolveCssColor(rawValue, fallbackHex) {
    const candidate = (rawValue || "").trim() || fallbackHex;
    if (typeof document !== "undefined") {
        if (!colorParserCtx) {
            const c = document.createElement("canvas");
            c.width = 1;
            c.height = 1;
            colorParserCtx = c.getContext("2d", { willReadFrequently: true });
        }
        if (colorParserCtx) {
            colorParserCtx.clearRect(0, 0, 1, 1);
            colorParserCtx.fillStyle = fallbackHex;
            colorParserCtx.fillStyle = candidate;
            const normalized = colorParserCtx.fillStyle;
            if (typeof normalized === "string" && normalized.startsWith("#")) {
                return new THREE.Color(normalized);
            }
            colorParserCtx.fillRect(0, 0, 1, 1);
            const px = colorParserCtx.getImageData(0, 0, 1, 1).data;
            return new THREE.Color(px[0] / 255, px[1] / 255, px[2] / 255);
        }
    }
    try {
        return new THREE.Color(candidate);
    } catch {
        return new THREE.Color(fallbackHex);
    }
}

function readThemePalette(el) {
    const rootStyle = getComputedStyle(document.documentElement);
    const elStyle = el ? getComputedStyle(el) : rootStyle;
    const readVar = (name, fallback) => {
        const v = elStyle.getPropertyValue(name) || rootStyle.getPropertyValue(name);
        return resolveCssColor(v, fallback);
    };
    const readHexStr = (name, fallback) => {
        const v = (elStyle.getPropertyValue(name) || rootStyle.getPropertyValue(name) || "").trim();
        return v || fallback;
    };

    return {
        bgPrimary: readVar("--ez-bg-primary", DEFAULT_THEME.bgPrimary),
        bgSecondary: readVar("--ez-bg-secondary", DEFAULT_THEME.bgSecondary),
        bgElevated: readVar("--ez-bg-elevated", DEFAULT_THEME.bgElevated),
        border: readVar("--ez-border", DEFAULT_THEME.border),
        gridMajor: readVar("--ez-grid-major", DEFAULT_THEME.gridMajor),
        gridMinor: readVar("--ez-grid-minor", DEFAULT_THEME.gridMinor),
        textPrimary: readVar("--ez-text-primary", DEFAULT_THEME.textPrimary),
        textSecondary: readVar("--ez-text-secondary", DEFAULT_THEME.textSecondary),
        accent: readVar("--ez-accent", DEFAULT_THEME.accent),
        accentHover: readVar("--ez-accent-hover", DEFAULT_THEME.accentHover),
        accentCyan: readVar("--ez-accent-cyan", DEFAULT_THEME.accentCyan),
        success: readVar("--ez-success", DEFAULT_THEME.success),
        warning: readVar("--ez-warning", DEFAULT_THEME.warning),
        danger: readVar("--ez-danger", DEFAULT_THEME.danger),
        css: {
            bgPrimary: readHexStr("--ez-bg-primary", DEFAULT_THEME.bgPrimary),
            bgSecondary: readHexStr("--ez-bg-secondary", DEFAULT_THEME.bgSecondary),
            border: readHexStr("--ez-border", DEFAULT_THEME.border),
            textPrimary: readHexStr("--ez-text-primary", DEFAULT_THEME.textPrimary),
            textSecondary: readHexStr("--ez-text-secondary", DEFAULT_THEME.textSecondary),
            accent: readHexStr("--ez-accent", DEFAULT_THEME.accent),
            accentCyan: readHexStr("--ez-accent-cyan", DEFAULT_THEME.accentCyan),
            success: readHexStr("--ez-success", DEFAULT_THEME.success),
            warning: readHexStr("--ez-warning", DEFAULT_THEME.warning),
            danger: readHexStr("--ez-danger", DEFAULT_THEME.danger),
        },
    };
}

function unpackBufferViews(meta, packedBytes) {
    let packedFloats = new Float32Array(0);
    if (packedBytes && packedBytes.byteLength >= 4) {
        if ((packedBytes.byteOffset % 4) === 0) {
            packedFloats = new Float32Array(
                packedBytes.buffer,
                packedBytes.byteOffset,
                Math.floor(packedBytes.byteLength / 4)
            );
        } else {
            const aligned = packedBytes.slice();
            packedFloats = new Float32Array(aligned.buffer);
        }
    }

    const slice = (s) => (!s || s.floatCount <= 0)
        ? new Float32Array(0)
        : packedFloats.subarray(s.floatOffset, s.floatOffset + s.floatCount);

    const b = meta?.buffers || {};
    return {
        nodePositions: slice(b.nodePositions),
        deformedNodePositions: slice(b.deformedNodePositions),
        memberFrames: slice(b.memberFrames),
        deformedSegments: slice(b.deformedSegments),
        diagramTriPositions: slice(b.diagramTriPositions),
        diagramTriSigns: slice(b.diagramTriSigns),
        diagramOutline: slice(b.diagramOutline),
        diagramOutlineSigns: slice(b.diagramOutlineSigns),
        reactionArrows: slice(b.reactionArrows),
        loadArrows: slice(b.loadArrows),
        shellTriPositions: slice(b.shellTriPositions),
        shellTriValues: slice(b.shellTriValues),
        shellEdges: slice(b.shellEdges),
        modeNodeBase: slice(b.modeNodeBase),
        modeNodeDelta: slice(b.modeNodeDelta),
        modeSegmentBase: slice(b.modeSegmentBase),
        modeSegmentDelta: slice(b.modeSegmentDelta),
        modeShellBase: slice(b.modeShellBase),
        modeShellDelta: slice(b.modeShellDelta),
        memberDcr: slice(b.memberDcr),
    };
}

function sampleDcrColor(dcr) {
    if (dcr === null || dcr === undefined || Number.isNaN(dcr) || dcr < 0) {
        return new THREE.Color(0x64748b);
    }
    if (dcr > 1.0) {
        return new THREE.Color(0xef4444);
    }
    const c = new THREE.Color();
    if (dcr <= 0.5) {
        const u = dcr / 0.5;
        c.setRGB(
            0.063 * (1 - u) + 0.133 * u,
            0.725 * (1 - u) + 0.773 * u,
            0.506 * (1 - u) + 0.369 * u
        );
    } else if (dcr <= 0.8) {
        const u = (dcr - 0.5) / 0.3;
        c.setRGB(
            0.133 * (1 - u) + 0.918 * u,
            0.773 * (1 - u) + 0.702 * u,
            0.369 * (1 - u) + 0.031 * u
        );
    } else {
        const u = (dcr - 0.8) / 0.2;
        c.setRGB(
            0.918 * (1 - u) + 0.976 * u,
            0.702 * (1 - u) + 0.451 * u,
            0.031 * (1 - u) + 0.086 * u
        );
    }
    return c;
}

function sampleHeatmapColor(tNorm, outColor) {
    // 5-stop scientific rainbow ramp: Blue (0) -> Cyan (0.25) -> Green (0.50) -> Yellow (0.75) -> Red (1.0)
    const t = Math.max(0, Math.min(1, tNorm));
    let r = 0, g = 0, b = 0;
    if (t < 0.25) {
        const u = t / 0.25;
        r = 0.145 * (1 - u) + 0.024 * u;
        g = 0.388 * (1 - u) + 0.714 * u;
        b = 0.922 * (1 - u) + 0.831 * u;
    } else if (t < 0.5) {
        const u = (t - 0.25) / 0.25;
        r = 0.024 * (1 - u) + 0.133 * u;
        g = 0.714 * (1 - u) + 0.773 * u;
        b = 0.831 * (1 - u) + 0.369 * u;
    } else if (t < 0.75) {
        const u = (t - 0.5) / 0.25;
        r = 0.133 * (1 - u) + 0.918 * u;
        g = 0.773 * (1 - u) + 0.702 * u;
        b = 0.369 * (1 - u) + 0.031 * u;
    } else {
        const u = (t - 0.75) / 0.25;
        r = 0.918 * (1 - u) + 0.937 * u;
        g = 0.702 * (1 - u) + 0.267 * u;
        b = 0.031 * (1 - u) + 0.267 * u;
    }
    outColor.setRGB(r, g, b);
}

function disposeObjectTree(group) {
    if (!group) {
        return;
    }
    group.traverse((obj) => {
        if (obj.geometry) {
            obj.geometry.dispose();
        }
        if (obj.material) {
            const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
            for (const mat of mats) {
                if (mat.map) {
                    mat.map.dispose();
                }
                mat.dispose();
            }
        }
    });
    group.clear();
}

function createTextSprite(text, textColorCss, bgColorCss, borderColorCss, worldHeight = 0.35) {
    const canvas = document.createElement("canvas");
    const ctx = canvas.getContext("2d");
    if (!ctx) {
        return null;
    }

    const font = "600 24px Inter, Segoe UI, sans-serif";
    ctx.font = font;
    const metrics = ctx.measureText(text);
    const padX = 12;
    const padY = 6;
    const w = Math.max(48, Math.ceil(metrics.width + padX * 2));
    const h = 36 + padY * 2;
    canvas.width = w;
    canvas.height = h;

    ctx.font = font;
    ctx.fillStyle = bgColorCss;
    ctx.globalAlpha = 0.88;
    ctx.beginPath();
    if (typeof ctx.roundRect === "function") {
        ctx.roundRect(1, 1, w - 2, h - 2, 7);
    } else {
        ctx.rect(1, 1, w - 2, h - 2);
    }
    ctx.fill();

    ctx.globalAlpha = 0.95;
    ctx.strokeStyle = borderColorCss;
    ctx.lineWidth = 2;
    ctx.stroke();

    ctx.globalAlpha = 1.0;
    ctx.fillStyle = textColorCss;
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(text, w / 2, h / 2);

    const texture = new THREE.CanvasTexture(canvas);
    texture.colorSpace = THREE.SRGBColorSpace;
    texture.minFilter = THREE.LinearFilter;
    const material = new THREE.SpriteMaterial({
        map: texture,
        transparent: true,
        depthTest: false,
        depthWrite: false,
    });
    const sprite = new THREE.Sprite(material);
    sprite.renderOrder = 25;
    sprite.scale.set(worldHeight * (w / h), worldHeight, 1);
    return sprite;
}

function ensureLoopWinding(points2D, wantClockwise) {
    const isCw = THREE.ShapeUtils.isClockWise(points2D);
    if (isCw !== wantClockwise) {
        return [...points2D].reverse();
    }
    return points2D;
}

function buildExtrudedSectionGeometry(profile) {
    const outerFlat = profile.outerLoopZyMeters || [];
    if (outerFlat.length < 6) {
        const g = new THREE.BoxGeometry(0.15, 0.25, 1.0);
        g.translate(0, 0, 0.5);
        return g;
    }

    // Map engineering local (-z, y) -> 2D shape (x, y) and extrude along +Z in [0, 1].
    const outerPts = [];
    for (let i = 0; i < outerFlat.length; i += 2) {
        outerPts.push(new THREE.Vector2(-outerFlat[i], outerFlat[i + 1]));
    }
    const ccwOuter = ensureLoopWinding(outerPts, false);
    const shape = new THREE.Shape(ccwOuter);

    const innerFlat = profile.innerLoopZyMeters || [];
    if (innerFlat.length >= 6) {
        const innerPts = [];
        for (let i = 0; i < innerFlat.length; i += 2) {
            innerPts.push(new THREE.Vector2(-innerFlat[i], innerFlat[i + 1]));
        }
        const cwInner = ensureLoopWinding(innerPts, true);
        shape.holes.push(new THREE.Path(cwInner));
    }

    const geom = new THREE.ExtrudeGeometry(shape, {
        depth: 1.0,
        steps: 1,
        bevelEnabled: false,
        curveSegments: 16,
    });
    geom.computeVertexNormals();
    return geom;
}

function getSectionGeometry(state, profileIndex) {
    if (profileIndex < 0 || !state.payload || !state.payload.sectionProfiles) {
        if (!state.fallbackSectionGeom) {
            const g = new THREE.BoxGeometry(0.12, 0.22, 1.0);
            g.translate(0, 0, 0.5);
            state.fallbackSectionGeom = g;
        }
        return state.fallbackSectionGeom;
    }

    const profile = state.payload.sectionProfiles[profileIndex];
    const cacheKey = `${profile.id}:${profile.shapeType}:${profile.approxDepthMeters}:${profile.approxWidthMeters}:${profile.outerLoopZyMeters.length}:${profile.innerLoopZyMeters.length}`;
    let entry = state.sectionGeometryCache.get(cacheKey);
    if (!entry) {
        const solid = buildExtrudedSectionGeometry(profile);
        const edges = new THREE.EdgesGeometry(solid, 28);
        entry = { solid, edges };
        state.sectionGeometryCache.set(cacheKey, entry);
    }
    return entry.solid;
}

function getSectionEdgeGeometry(state, profileIndex) {
    if (profileIndex < 0 || !state.payload || !state.payload.sectionProfiles) {
        return null;
    }
    const profile = state.payload.sectionProfiles[profileIndex];
    const cacheKey = `${profile.id}:${profile.shapeType}:${profile.approxDepthMeters}:${profile.approxWidthMeters}:${profile.outerLoopZyMeters.length}:${profile.innerLoopZyMeters.length}`;
    getSectionGeometry(state, profileIndex);
    const entry = state.sectionGeometryCache.get(cacheKey);
    return entry ? entry.edges : null;
}

function clearSectionCache(state) {
    for (const entry of state.sectionGeometryCache.values()) {
        entry.solid.dispose();
        entry.edges.dispose();
    }
    state.sectionGeometryCache.clear();
    if (state.fallbackSectionGeom) {
        state.fallbackSectionGeom.dispose();
        state.fallbackSectionGeom = null;
    }
}

function computeMemberMatrix(frames, idx) {
    const o = idx * 15;
    const ix = frames[o];
    const iy = frames[o + 1];
    const iz = frames[o + 2];
    const jx = frames[o + 3];
    const jy = frames[o + 4];
    const jz = frames[o + 5];
    const len = Math.hypot(jx - ix, jy - iy, jz - iz);

    const exX = frames[o + 6];
    const exY = frames[o + 7];
    const exZ = frames[o + 8];
    const eyX = frames[o + 9];
    const eyY = frames[o + 10];
    const eyZ = frames[o + 11];
    const ezX = frames[o + 12];
    const ezY = frames[o + 13];
    const ezZ = frames[o + 14];

    // Right-handed basis: (-ez, +ey, L*ex) -> det = +1, matches P_world = P_I + x*ex + y*ey + z*ez
    const m = new THREE.Matrix4();
    m.set(
        -ezX, eyX, exX * len, ix,
        -ezY, eyY, exY * len, iy,
        -ezZ, eyZ, exZ * len, iz,
        0, 0, 0, 1
    );
    return m;
}

function buildGridGroup(state) {
    disposeObjectTree(state.gridGroup);
    const payload = state.payload;
    if (!payload || !payload.showGrid) {
        return;
    }

    const theme = state.theme;
    const spacing = Math.max(0.05, payload.gridSpacingMeters || 1.0);
    const diag = Math.max(8, payload.diagonalMeters || 14);
    const halfSpan = Math.ceil((diag * 1.4) / spacing) * spacing;
    const clampedHalf = Math.min(Math.max(halfSpan, spacing * 10), spacing * 60);
    const divisions = Math.max(2, Math.round((clampedHalf * 2) / spacing));

    const grid = new THREE.GridHelper(clampedHalf * 2, divisions, theme.gridMajor, theme.gridMinor);
    const mats = Array.isArray(grid.material) ? grid.material : [grid.material];
    for (let i = 0; i < mats.length; i++) {
        mats[i].transparent = true;
        mats[i].opacity = i === 0 ? 0.55 : 0.35;
        mats[i].depthWrite = false;
    }

    const activeView = getEffectiveView(state);
    if (activeView === "XY") {
        grid.rotation.x = Math.PI / 2;
        grid.position.set(0, 0, -0.002);
    } else if (activeView === "YZ") {
        grid.rotation.z = Math.PI / 2;
        grid.position.set(-0.002, 0, 0);
    } else {
        grid.position.set(0, -0.002, 0);
    }
    state.gridGroup.add(grid);

    // Subtle origin axis triad
    const axisLen = Math.max(spacing * 1.6, diag * 0.08);
    const axisPos = new Float32Array([
        0, 0, 0, axisLen, 0, 0,
        0, 0, 0, 0, axisLen, 0,
        0, 0, 0, 0, 0, axisLen,
    ]);
    const cX = theme.danger;
    const cY = theme.success;
    const cZ = theme.accent;
    const axisColors = new Float32Array([
        cX.r, cX.g, cX.b, cX.r, cX.g, cX.b,
        cY.r, cY.g, cY.b, cY.r, cY.g, cY.b,
        cZ.r, cZ.g, cZ.b, cZ.r, cZ.g, cZ.b,
    ]);
    const axisGeom = new THREE.BufferGeometry();
    axisGeom.setAttribute("position", new THREE.BufferAttribute(axisPos, 3));
    axisGeom.setAttribute("color", new THREE.BufferAttribute(axisColors, 3));
    const axisMat = new THREE.LineBasicMaterial({ vertexColors: true, transparent: true, opacity: 0.9 });
    state.gridGroup.add(new THREE.LineSegments(axisGeom, axisMat));
}

function rebuildSceneMeshes(state) {
    const payload = state.payload;
    if (!payload) {
        return;
    }

    const theme = state.theme;
    const diag = Math.max(1.0, payload.diagonalMeters || 14.0);
    const nodeRadius = Math.max(0.05, Math.min(0.24, diag * 0.009));
    const supportScale = Math.max(0.18, Math.min(0.65, diag * 0.025));

    disposeObjectTree(state.modelGroup);
    disposeObjectTree(state.overlayGroup);
    disposeObjectTree(state.labelGroup);

    state.nodeMeshes.clear();
    state.memberCenterMeshes.clear();
    state.memberExtrudedMeshes.clear();
    state.shellMesh = null;
    state.shellTriToShellId = [];
    state.shellHighlightGroup = null;
    state.modeAnimBuffers = [];

    const views = state.views;
    const nodePos = views.nodePositions;
    const nodeIds = payload.nodeIds || [];
    const supportTypes = payload.supportTypes || [];

    // 1. Nodes + Support symbols
    const nodeSphereGeom = new THREE.SphereGeometry(nodeRadius, 14, 12);
    const labelStride = nodeIds.length > 48 ? Math.ceil(nodeIds.length / 40) : 1;

    for (let i = 0; i < nodeIds.length; i++) {
        const id = nodeIds[i];
        const x = nodePos[i * 3];
        const y = nodePos[i * 3 + 1];
        const z = nodePos[i * 3 + 2];

        const mat = new THREE.MeshStandardMaterial({
            color: theme.textPrimary,
            roughness: 0.4,
            metalness: 0.1,
        });
        const mesh = new THREE.Mesh(nodeSphereGeom.clone(), mat);
        mesh.position.set(x, y, z);
        mesh.userData = { kind: "node", id };
        mesh.renderOrder = 6;
        state.modelGroup.add(mesh);
        state.nodeMeshes.set(id, mesh);

        const sup = supportTypes[i] || 0;
        if (sup > 0) {
            const supObj = createSupportVisual(sup, supportScale, theme);
            supObj.position.set(x, y, z);
            state.modelGroup.add(supObj);
        }

        if (payload.showLabels && (i % labelStride === 0 || id === state.selectedNodeId)) {
            const lbl = createTextSprite(id, theme.css.textPrimary, theme.css.bgSecondary, theme.css.border, nodeRadius * 3.1);
            if (lbl) {
                lbl.position.set(x + nodeRadius * 1.4, y + nodeRadius * 1.4, z);
                state.labelGroup.add(lbl);
            }
        }
    }
    nodeSphereGeom.dispose();

    // 2. Members (Centerlines + Optional Extruded 3D Sections)
    const memberIds = payload.memberIds || [];
    const memberTypes = payload.memberTypes || [];
    const memberSectionIndices = payload.memberSectionIndices || [];
    const frames = views.memberFrames;
    const memberDcr = views.memberDcr || new Float32Array(0);
    const hasDcrOverlay = !!payload.showDesignDcrOverlay && memberDcr.length === memberIds.length;
    const memberLabelStride = memberIds.length > 56 ? Math.ceil(memberIds.length / 48) : 1;

    for (let i = 0; i < memberIds.length; i++) {
        const id = memberIds[i];
        const isTruss = memberTypes[i] === 1;
        const o = i * 15;
        const ix = frames[o];
        const iy = frames[o + 1];
        const iz = frames[o + 2];
        const jx = frames[o + 3];
        const jy = frames[o + 4];
        const jz = frames[o + 5];

        const dcrVal = hasDcrOverlay ? memberDcr[i] : -1;
        const baseColor = hasDcrOverlay
            ? sampleDcrColor(dcrVal)
            : (isTruss ? theme.success : theme.accent);

        // Crisp centerline
        const lineGeom = new THREE.BufferGeometry();
        lineGeom.setAttribute("position", new THREE.Float32BufferAttribute([ix, iy, iz, jx, jy, jz], 3));
        const lineMat = new THREE.LineBasicMaterial({
            color: baseColor,
            transparent: payload.showExtrudedSections,
            opacity: payload.showExtrudedSections ? 0.55 : 1.0,
        });
        const line = new THREE.Line(lineGeom, lineMat);
        line.userData = { kind: "member", id, baseColor };
        state.modelGroup.add(line);
        state.memberCenterMeshes.set(id, line);

        // Extruded 3D cross-section preview
        if (payload.showExtrudedSections) {
            const secIdx = memberSectionIndices[i];
            const solidGeom = getSectionGeometry(state, secIdx);
            const mat4 = computeMemberMatrix(frames, i);

            const secMat = new THREE.MeshStandardMaterial({
                color: baseColor,
                roughness: 0.42,
                metalness: 0.25,
                transparent: payload.diagramLegend !== null && payload.diagramLegend !== undefined,
                opacity: payload.diagramLegend ? 0.55 : 0.92,
            });
            const secMesh = new THREE.Mesh(solidGeom.clone(), secMat);
            secMesh.applyMatrix4(mat4);
            secMesh.userData = { kind: "member", id, baseColor };
            state.modelGroup.add(secMesh);

            const edgeGeom = getSectionEdgeGeometry(state, secIdx);
            if (edgeGeom) {
                const edgeMat = new THREE.LineBasicMaterial({
                    color: theme.bgPrimary,
                    transparent: true,
                    opacity: 0.45,
                });
                const edgeLines = new THREE.LineSegments(edgeGeom.clone(), edgeMat);
                edgeLines.applyMatrix4(mat4);
                state.modelGroup.add(edgeLines);
            }

            state.memberExtrudedMeshes.set(id, secMesh);
        }

        if (payload.showLabels && (i % memberLabelStride === 0 || id === state.selectedMemberId)) {
            const mx = (ix + jx) * 0.5;
            const my = (iy + jy) * 0.5;
            const mz = (iz + jz) * 0.5;
            const labelText = (hasDcrOverlay && dcrVal >= 0)
                ? `${id}: ${dcrVal >= 99.9 ? ">99" : dcrVal.toFixed(2)}`
                : id;
            const labelFg = (hasDcrOverlay && dcrVal > 1.0)
                ? theme.css.danger
                : (hasDcrOverlay && dcrVal >= 0 ? theme.css.textPrimary : theme.css.textSecondary);
            const labelBorder = (hasDcrOverlay && dcrVal > 1.0) ? theme.css.danger : theme.css.border;
            const lbl = createTextSprite(labelText, labelFg, theme.css.bgPrimary, labelBorder, nodeRadius * 2.8);
            if (lbl) {
                lbl.position.set(mx, my + nodeRadius * 1.5, mz);
                state.labelGroup.add(lbl);
            }
        }
    }

    // 2.5 Plate/Shell Meshes, Scalar Stress/Moment Contours & Wireframe Outlines
    const shPos = views.shellTriPositions;
    const shVals = views.shellTriValues;
    const shellIds = payload.shellIds || [];
    const shellTriCounts = payload.shellTriCounts || [];
    if (shPos.length >= 9) {
        const triCount = Math.floor(shPos.length / 9);
        const triToShell = new Array(triCount);
        let tCursor = 0;
        for (let si = 0; si < shellIds.length && si < shellTriCounts.length; si++) {
            const c = shellTriCounts[si];
            for (let k = 0; k < c && tCursor < triCount; k++) {
                triToShell[tCursor++] = shellIds[si];
            }
        }
        state.shellTriToShellId = triToShell;

        const hasContour = !!payload.shellContourLegend && shVals.length * 3 === shPos.length;
        const shGeom = new THREE.BufferGeometry();
        shGeom.setAttribute("position", new THREE.BufferAttribute(shPos, 3));
        shGeom.computeVertexNormals();

        let shMat;
        if (hasContour) {
            const vertCount = shVals.length;
            const colors = new Float32Array(vertCount * 3);
            const colTmp = new THREE.Color();
            for (let i = 0; i < vertCount; i++) {
                const v = shVals[i];
                if (v < 0) {
                    colTmp.setRGB(0.28, 0.34, 0.42);
                } else {
                    sampleHeatmapColor(v, colTmp);
                }
                colors[i * 3] = colTmp.r;
                colors[i * 3 + 1] = colTmp.g;
                colors[i * 3 + 2] = colTmp.b;
            }
            shGeom.setAttribute("color", new THREE.BufferAttribute(colors, 3));
            shMat = new THREE.MeshBasicMaterial({
                vertexColors: true,
                side: THREE.DoubleSide,
                transparent: true,
                opacity: payload.modeLegend ? 0.22 : 0.88,
                polygonOffset: true,
                polygonOffsetFactor: 1,
                polygonOffsetUnits: 1,
            });
        } else {
            shMat = new THREE.MeshStandardMaterial({
                color: new THREE.Color(0x475569),
                roughness: 0.65,
                metalness: 0.15,
                side: THREE.DoubleSide,
                transparent: true,
                opacity: payload.modeLegend ? 0.18 : 0.72,
                polygonOffset: true,
                polygonOffsetFactor: 1,
                polygonOffsetUnits: 1,
            });
        }

        const shellMesh = new THREE.Mesh(shGeom, shMat);
        shellMesh.renderOrder = 4;
        state.modelGroup.add(shellMesh);
        state.shellMesh = shellMesh;

        if (payload.showShellWireframe && views.shellEdges.length >= 6) {
            const edgeGeom = new THREE.BufferGeometry();
            edgeGeom.setAttribute("position", new THREE.BufferAttribute(views.shellEdges, 3));
            const edgeMat = new THREE.LineBasicMaterial({
                color: theme.textSecondary,
                transparent: true,
                opacity: payload.modeLegend ? 0.28 : 0.68,
            });
            const edgeLines = new THREE.LineSegments(edgeGeom, edgeMat);
            edgeLines.renderOrder = 5;
            state.modelGroup.add(edgeLines);
        }

        const highlightGroup = new THREE.Group();
        state.overlayGroup.add(highlightGroup);
        state.shellHighlightGroup = highlightGroup;
    }

    // 3. Scaled Deformed Shape Overlay (suppressed when an active Eigenmode animates instead)
    if (payload.showDeformedShape && !payload.modeLegend) {
        const defSegs = views.deformedSegments;
        if (defSegs.length >= 6) {
            const defGeom = new THREE.BufferGeometry();
            defGeom.setAttribute("position", new THREE.BufferAttribute(defSegs, 3));
            const defMat = new THREE.LineBasicMaterial({
                color: theme.warning,
                transparent: true,
                opacity: 0.95,
            });
            const defLine = new THREE.LineSegments(defGeom, defMat);
            defLine.renderOrder = 8;
            state.overlayGroup.add(defLine);
        }

        const defNodes = views.deformedNodePositions;
        if (defNodes.length >= 3) {
            const ptsGeom = new THREE.BufferGeometry();
            ptsGeom.setAttribute("position", new THREE.BufferAttribute(defNodes, 3));
            const ptsMat = new THREE.PointsMaterial({
                color: theme.warning,
                size: 6,
                sizeAttenuation: false,
            });
            state.overlayGroup.add(new THREE.Points(ptsGeom, ptsMat));
        }
    }

    // 3.5 Zero-Allocation 60 fps Animated Modal / Buckling Mode Shape Buffers
    if (payload.modeLegend) {
        const animTargets = [];
        const addAnimAttr = (baseArr, deltaArr, meshOrObj, isShell) => {
            if (baseArr.length >= 3 && deltaArr.length === baseArr.length) {
                const working = new Float32Array(baseArr);
                const geom = new THREE.BufferGeometry();
                const posAttr = new THREE.BufferAttribute(working, 3);
                posAttr.setUsage(THREE.DynamicDrawUsage);
                geom.setAttribute("position", posAttr);
                if (isShell) {
                    geom.computeVertexNormals();
                }
                const obj = meshOrObj(geom);
                obj.frustumCulled = false;
                state.overlayGroup.add(obj);
                animTargets.push({ base: baseArr, delta: deltaArr, working, attr: posAttr });
            }
        };

        addAnimAttr(views.modeShellBase, views.modeShellDelta, (geom) => {
            const mat = new THREE.MeshStandardMaterial({
                color: theme.accent,
                roughness: 0.45,
                metalness: 0.2,
                side: THREE.DoubleSide,
                transparent: true,
                opacity: 0.56,
            });
            const mesh = new THREE.Mesh(geom, mat);
            mesh.renderOrder = 9;
            return mesh;
        }, true);

        addAnimAttr(views.modeSegmentBase, views.modeSegmentDelta, (geom) => {
            const mat = new THREE.LineBasicMaterial({
                color: theme.accent,
                transparent: true,
                opacity: 0.96,
            });
            const line = new THREE.LineSegments(geom, mat);
            line.renderOrder = 10;
            return line;
        }, false);

        addAnimAttr(views.modeNodeBase, views.modeNodeDelta, (geom) => {
            const mat = new THREE.PointsMaterial({
                color: theme.warning,
                size: 6,
                sizeAttenuation: false,
            });
            const pts = new THREE.Points(geom, mat);
            pts.renderOrder = 11;
            return pts;
        }, false);

        state.modeAnimBuffers = animTargets;
    }

    // 4. Color-filled Axial / Shear / Moment / Torsion Diagram
    const triPos = views.diagramTriPositions;
    const triSigns = views.diagramTriSigns;
    if (triPos.length >= 9 && triSigns.length * 3 === triPos.length) {
        const colors = buildDiagramVertexColors(triSigns, theme);
        const triGeom = new THREE.BufferGeometry();
        triGeom.setAttribute("position", new THREE.BufferAttribute(triPos, 3));
        triGeom.setAttribute("color", new THREE.BufferAttribute(colors, 3));

        const triMat = new THREE.MeshBasicMaterial({
            vertexColors: true,
            side: THREE.DoubleSide,
            transparent: true,
            opacity: 0.42,
            depthWrite: false,
        });
        const triMesh = new THREE.Mesh(triGeom, triMat);
        triMesh.renderOrder = 9;
        state.overlayGroup.add(triMesh);
    }

    const outPos = views.diagramOutline;
    const outSigns = views.diagramOutlineSigns;
    if (outPos.length >= 6 && outSigns.length * 3 === outPos.length) {
        const outColors = buildDiagramVertexColors(outSigns, theme);
        const outGeom = new THREE.BufferGeometry();
        outGeom.setAttribute("position", new THREE.BufferAttribute(outPos, 3));
        outGeom.setAttribute("color", new THREE.BufferAttribute(outColors, 3));

        const outMat = new THREE.LineBasicMaterial({
            vertexColors: true,
            transparent: true,
            opacity: 0.98,
        });
        const outLines = new THREE.LineSegments(outGeom, outMat);
        outLines.renderOrder = 10;
        state.overlayGroup.add(outLines);
    }

    // 5. Support Reaction Arrows & Labels
    if (payload.showReactionArrows) {
        buildReactionVisuals(state, payload, diag, nodeRadius, theme);
    }

    // 6. Applied Load Preview Arrows
    if (payload.showAppliedLoads) {
        buildLoadPreviewVisuals(state, payload, theme);
    }

    applySelectionHighlights(state);
}

function buildDiagramVertexColors(signs, theme) {
    const count = signs.length;
    const colors = new Float32Array(count * 3);
    const posCol = theme.accent;
    const posPeak = theme.success;
    const negCol = theme.danger;

    for (let i = 0; i < count; i++) {
        const s = signs[i];
        const mag = Math.min(1.0, Math.abs(s));
        let r, g, b;
        if (s >= 0) {
            r = posCol.r + (posPeak.r - posCol.r) * (mag * 0.45);
            g = posCol.g + (posPeak.g - posCol.g) * (mag * 0.45);
            b = posCol.b + (posPeak.b - posCol.b) * (mag * 0.45);
        } else {
            r = negCol.r;
            g = negCol.g * (1.0 - mag * 0.15);
            b = negCol.b * (1.0 - mag * 0.15);
        }
        const o = i * 3;
        colors[o] = r;
        colors[o + 1] = g;
        colors[o + 2] = b;
    }
    return colors;
}

function createSupportVisual(supportType, scale, theme) {
    const group = new THREE.Group();
    const fillMat = new THREE.MeshStandardMaterial({
        color: theme.bgElevated,
        roughness: 0.7,
        metalness: 0.1,
    });
    const edgeMat = new THREE.MeshStandardMaterial({
        color: theme.danger,
        roughness: 0.45,
        metalness: 0.2,
    });

    if (supportType === 1) {
        // Fixed support: rigid anchor block
        const geom = new THREE.BoxGeometry(scale * 1.25, scale * 0.48, scale * 1.25);
        const mesh = new THREE.Mesh(geom, edgeMat);
        mesh.position.set(0, -scale * 0.24, 0);
        group.add(mesh);
    } else if (supportType === 2) {
        // Pinned support: 4-sided pyramid / cone apex at node
        const geom = new THREE.ConeGeometry(scale * 0.58, scale * 0.92, 4);
        geom.rotateY(Math.PI / 4);
        const mesh = new THREE.Mesh(geom, edgeMat);
        mesh.position.set(0, -scale * 0.46, 0);
        group.add(mesh);
    } else if (supportType === 3) {
        // Roller support: sphere + base plate
        const sphereGeom = new THREE.SphereGeometry(scale * 0.36, 12, 10);
        const sphere = new THREE.Mesh(sphereGeom, edgeMat);
        sphere.position.set(0, -scale * 0.36, 0);
        group.add(sphere);

        const plateGeom = new THREE.BoxGeometry(scale * 1.1, scale * 0.14, scale * 1.1);
        const plate = new THREE.Mesh(plateGeom, fillMat);
        plate.position.set(0, -scale * 0.78, 0);
        group.add(plate);
    } else {
        // Elastic spring: stacked octagons / torus indicator
        const springGeom = new THREE.OctahedronGeometry(scale * 0.42, 0);
        const springMat = new THREE.MeshStandardMaterial({
            color: theme.warning,
            wireframe: true,
        });
        const spring = new THREE.Mesh(springGeom, springMat);
        spring.position.set(0, -scale * 0.45, 0);
        group.add(spring);
    }

    return group;
}

function addVectorArrow(group, tipVec, dirVec, length, color, shaftRadiusFactor = 0.045) {
    const dir = dirVec.clone().normalize();
    const headLen = Math.min(length * 0.28, length * 0.4);
    const shaftLen = Math.max(0.01, length - headLen);
    const radius = Math.max(0.015, length * shaftRadiusFactor);

    // Arrow points INTO tipVec along dir: start = tipVec - dir * length
    const start = tipVec.clone().addScaledVector(dir, -length);
    const headBase = tipVec.clone().addScaledVector(dir, -headLen);

    const quat = new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 1, 0), dir);

    const shaftGeom = new THREE.CylinderGeometry(radius * 0.55, radius * 0.55, shaftLen, 8);
    const shaftMat = new THREE.MeshBasicMaterial({ color });
    const shaft = new THREE.Mesh(shaftGeom, shaftMat);
    shaft.quaternion.copy(quat);
    shaft.position.copy(start).addScaledVector(dir, shaftLen * 0.5);
    shaft.renderOrder = 14;
    group.add(shaft);

    const coneGeom = new THREE.ConeGeometry(radius * 1.75, headLen, 10);
    const cone = new THREE.Mesh(coneGeom, shaftMat.clone());
    cone.quaternion.copy(quat);
    cone.position.copy(headBase).addScaledVector(dir, headLen * 0.5);
    cone.renderOrder = 14;
    group.add(cone);
}

function buildReactionVisuals(state, payload, diag, nodeRadius, theme) {
    const raw = state.views.reactionArrows;
    const labels = payload.reactionLabels || [];
    const count = Math.floor(raw.length / 9);
    if (count === 0) {
        return;
    }

    let maxForce = 0;
    let maxMoment = 0;
    for (let i = 0; i < count; i++) {
        const o = i * 9;
        const f = Math.hypot(raw[o + 3], raw[o + 4], raw[o + 5]);
        const m = Math.hypot(raw[o + 6], raw[o + 7], raw[o + 8]);
        if (f > maxForce) maxForce = f;
        if (m > maxMoment) maxMoment = m;
    }

    const baseLen = Math.max(0.45, Math.min(2.4, diag * 0.14));

    for (let i = 0; i < count; i++) {
        const o = i * 9;
        const tip = new THREE.Vector3(raw[o], raw[o + 1], raw[o + 2]);
        const fVec = new THREE.Vector3(raw[o + 3], raw[o + 4], raw[o + 5]);
        const mVec = new THREE.Vector3(raw[o + 6], raw[o + 7], raw[o + 8]);
        const fMag = fVec.length();
        const mMag = mVec.length();

        let labelPos = tip.clone().add(new THREE.Vector3(0, -baseLen * 0.75, 0));

        if (maxForce > 1e-6 && fMag > maxForce * 1e-5) {
            const len = baseLen * (0.4 + 0.6 * (fMag / maxForce));
            addVectorArrow(state.overlayGroup, tip, fVec, len, theme.success);
            const dir = fVec.clone().normalize();
            labelPos = tip.clone().addScaledVector(dir, -(len + nodeRadius * 2.2));
        }

        if (maxMoment > 1e-6 && mMag > maxMoment * 1e-5) {
            const arcRadius = baseLen * 0.34;
            const torusGeom = new THREE.TorusGeometry(arcRadius, arcRadius * 0.11, 8, 22, Math.PI * 1.45);
            const torusMat = new THREE.MeshBasicMaterial({ color: theme.accentHover });
            const torus = new THREE.Mesh(torusGeom, torusMat);
            const quat = new THREE.Quaternion().setFromUnitVectors(
                new THREE.Vector3(0, 0, 1),
                mVec.clone().normalize()
            );
            torus.quaternion.copy(quat);
            torus.position.copy(tip);
            torus.renderOrder = 15;
            state.overlayGroup.add(torus);
        }

        if (payload.showLabels && i < labels.length && labels[i]) {
            const lbl = createTextSprite(labels[i], theme.css.success, theme.css.bgPrimary, theme.css.success, nodeRadius * 2.9);
            if (lbl) {
                lbl.position.copy(labelPos);
                state.labelGroup.add(lbl);
            }
        }
    }
}

function buildLoadPreviewVisuals(state, payload, theme) {
    const raw = state.views.loadArrows;
    const count = Math.floor(raw.length / 6);
    for (let i = 0; i < count; i++) {
        const o = i * 6;
        const tip = new THREE.Vector3(raw[o], raw[o + 1], raw[o + 2]);
        const vec = new THREE.Vector3(raw[o + 3], raw[o + 4], raw[o + 5]);
        const len = vec.length();
        if (len > 1e-5) {
            addVectorArrow(state.overlayGroup, tip, vec, len, theme.warning, 0.04);
        }
    }
}

function applySelectionHighlights(state) {
    const theme = state.theme;
    const selNode = state.selectedNodeId;
    const selMember = state.selectedMemberId;
    const hovNode = state.hoveredNodeId;
    const hovMember = state.hoveredMemberId;

    for (const [id, mesh] of state.nodeMeshes.entries()) {
        if (id === selNode) {
            mesh.material.color.copy(theme.warning);
            mesh.scale.setScalar(1.45);
        } else if (id === hovNode) {
            mesh.material.color.copy(theme.accentHover);
            mesh.scale.setScalar(1.25);
        } else {
            mesh.material.color.copy(theme.textPrimary);
            mesh.scale.setScalar(1.0);
        }
    }

    for (const [id, line] of state.memberCenterMeshes.entries()) {
        const baseColor = line.userData.baseColor || theme.accent;
        if (id === selMember) {
            line.material.color.copy(theme.warning);
        } else if (id === hovMember) {
            line.material.color.copy(theme.accentHover);
        } else {
            line.material.color.copy(baseColor);
        }
    }

    for (const [id, mesh] of state.memberExtrudedMeshes.entries()) {
        const baseColor = mesh.userData.baseColor || theme.accent;
        if (id === selMember) {
            mesh.material.color.copy(theme.warning);
            mesh.material.emissive.copy(theme.warning);
            mesh.material.emissiveIntensity = 0.28;
        } else if (id === hovMember) {
            mesh.material.color.copy(theme.accentHover);
            mesh.material.emissive.copy(theme.accentHover);
            mesh.material.emissiveIntensity = 0.16;
        } else {
            mesh.material.color.copy(baseColor);
            mesh.material.emissive.setHex(0x000000);
            mesh.material.emissiveIntensity = 0.0;
        }
    }

    if (state.shellHighlightGroup) {
        disposeObjectTree(state.shellHighlightGroup);
        if (state.selectedShellId && state.payload && state.views && viewsHasSelectedShell(state)) {
            const shellIds = state.payload.shellIds || [];
            const triCounts = state.payload.shellTriCounts || [];
            const shPos = state.views.shellTriPositions;
            const idx = shellIds.indexOf(state.selectedShellId);
            if (idx >= 0) {
                let triOffset = 0;
                for (let k = 0; k < idx; k++) {
                    triOffset += triCounts[k] || 0;
                }
                const triCount = triCounts[idx] || 0;
                const vertStart = triOffset * 9;
                const vertLen = triCount * 9;
                if (vertLen >= 9 && vertStart + vertLen <= shPos.length) {
                    const hlPos = shPos.subarray(vertStart, vertStart + vertLen);
                    const hlGeom = new THREE.BufferGeometry();
                    hlGeom.setAttribute("position", new THREE.BufferAttribute(hlPos.slice(), 3));
                    const hlMat = new THREE.MeshBasicMaterial({
                        color: theme.warning,
                        side: THREE.DoubleSide,
                        transparent: true,
                        opacity: 0.32,
                        depthWrite: false,
                    });
                    const hlMesh = new THREE.Mesh(hlGeom, hlMat);
                    hlMesh.renderOrder = 12;
                    state.shellHighlightGroup.add(hlMesh);
                }
            }
        }
    }
}

function viewsHasSelectedShell(state) {
    return !!(state.views && state.views.shellTriPositions && state.views.shellTriPositions.length >= 9);
}

function getEffectiveView(state) {
    if (state.payload && state.payload.is2DLocked) {
        return "XY";
    }
    return state.requestedView || "Iso";
}

function configureCameraAndControls(state, resetView = false) {
    const view = getEffectiveView(state);
    const is2DLocked = !!(state.payload && state.payload.is2DLocked);
    const useOrtho = is2DLocked || view !== "Iso";

    const nextCam = useOrtho ? state.orthoCamera : state.perspCamera;
    if (state.activeCamera !== nextCam) {
        state.activeCamera = nextCam;
        state.controls.object = nextCam;
    }

    const tool = state.toolMode || "Select";
    if (is2DLocked) {
        state.controls.enableRotate = false;
        state.controls.mouseButtons = {
            LEFT: (tool === "DrawNode" || tool === "DrawMember") ? null : THREE.MOUSE.PAN,
            MIDDLE: THREE.MOUSE.PAN,
            RIGHT: THREE.MOUSE.PAN,
        };
    } else if (tool === "Pan") {
        state.controls.enableRotate = false;
        state.controls.mouseButtons = {
            LEFT: THREE.MOUSE.PAN,
            MIDDLE: THREE.MOUSE.PAN,
            RIGHT: THREE.MOUSE.PAN,
        };
    } else if (tool === "DrawNode" || tool === "DrawMember") {
        state.controls.enableRotate = true;
        state.controls.mouseButtons = {
            LEFT: null,
            MIDDLE: THREE.MOUSE.PAN,
            RIGHT: THREE.MOUSE.ROTATE,
        };
    } else {
        state.controls.enableRotate = true;
        state.controls.mouseButtons = {
            LEFT: THREE.MOUSE.ROTATE,
            MIDDLE: THREE.MOUSE.DOLLY,
            RIGHT: THREE.MOUSE.PAN,
        };
    }

    if (resetView) {
        fitCameraToBounds(state);
    } else {
        state.controls.update();
    }
}

function fitCameraToBounds(state) {
    const payload = state.payload;
    const bMin = payload?.boundsMin || [-5, -5, -5];
    const bMax = payload?.boundsMax || [5, 5, 5];
    const centerArr = payload?.center || [0, 0, 0];

    const cx = centerArr[0];
    const cy = centerArr[1];
    const cz = centerArr[2];
    const spanX = Math.max(2.0, bMax[0] - bMin[0]);
    const spanY = Math.max(2.0, bMax[1] - bMin[1]);
    const spanZ = Math.max(2.0, bMax[2] - bMin[2]);
    const diag = Math.max(4.0, payload?.diagonalMeters || Math.hypot(spanX, spanY, spanZ));

    const aspect = Math.max(0.1, state.width / Math.max(1, state.height));
    const view = getEffectiveView(state);
    const dist = Math.max(diag * 1.55, 8.0);

    state.controls.target.set(cx, cy, cz);

    if (view === "XY") {
        const halfH = Math.max(spanY * 0.68, (spanX / aspect) * 0.68, 3.0);
        updateOrthoFrustum(state, halfH, aspect);
        state.orthoCamera.position.set(cx, cy, cz + dist);
        state.orthoCamera.up.set(0, 1, 0);
        state.orthoCamera.zoom = 1.0;
        state.orthoCamera.updateProjectionMatrix();
    } else if (view === "XZ") {
        const halfH = Math.max(spanZ * 0.68, (spanX / aspect) * 0.68, 3.0);
        updateOrthoFrustum(state, halfH, aspect);
        state.orthoCamera.position.set(cx, cy + dist, cz);
        state.orthoCamera.up.set(0, 0, -1);
        state.orthoCamera.zoom = 1.0;
        state.orthoCamera.updateProjectionMatrix();
    } else if (view === "YZ") {
        const halfH = Math.max(spanY * 0.68, (spanZ / aspect) * 0.68, 3.0);
        updateOrthoFrustum(state, halfH, aspect);
        state.orthoCamera.position.set(cx + dist, cy, cz);
        state.orthoCamera.up.set(0, 1, 0);
        state.orthoCamera.zoom = 1.0;
        state.orthoCamera.updateProjectionMatrix();
    } else {
        state.perspCamera.aspect = aspect;
        state.perspCamera.position.set(cx + diag * 0.95, cy + diag * 0.72, cz + diag * 1.15);
        state.perspCamera.up.set(0, 1, 0);
        state.perspCamera.updateProjectionMatrix();
    }

    state.controls.update();
}

function updateOrthoFrustum(state, halfHeight, aspect) {
    state.orthoHalfHeight = halfHeight;
    state.orthoCamera.left = -halfHeight * aspect;
    state.orthoCamera.right = halfHeight * aspect;
    state.orthoCamera.top = halfHeight;
    state.orthoCamera.bottom = -halfHeight;
    state.orthoCamera.updateProjectionMatrix();
}

function projectToScreen(state, x, y, z) {
    const v = new THREE.Vector3(x, y, z).project(state.activeCamera);
    return {
        x: (v.x * 0.5 + 0.5) * state.width,
        y: (-v.y * 0.5 + 0.5) * state.height,
        ndcZ: v.z,
    };
}

function distToSegment2D(px, py, ax, ay, bx, by) {
    const dx = bx - ax;
    const dy = by - ay;
    const lenSq = dx * dx + dy * dy;
    if (lenSq <= 1e-9) {
        return Math.hypot(px - ax, py - ay);
    }
    const t = Math.max(0, Math.min(1, ((px - ax) * dx + (py - ay) * dy) / lenSq));
    return Math.hypot(px - (ax + t * dx), py - (ay + t * dy));
}

function pickNearestEntity(state, localX, localY, nodesOnly = false, radiusPx = 13) {
    const payload = state.payload;
    if (!payload) {
        return null;
    }

    const nodeIds = payload.nodeIds || [];
    const nodePos = state.views ? state.views.nodePositions : new Float32Array(0);
    let bestNode = null;
    let bestNodeDist = radiusPx;

    for (let i = 0; i < nodeIds.length; i++) {
        const sc = projectToScreen(state, nodePos[i * 3], nodePos[i * 3 + 1], nodePos[i * 3 + 2]);
        if (sc.ndcZ < -1 || sc.ndcZ > 1) continue;
        const d = Math.hypot(localX - sc.x, localY - sc.y);
        if (d <= bestNodeDist) {
            bestNodeDist = d;
            bestNode = {
                kind: "node",
                id: nodeIds[i],
                x: nodePos[i * 3],
                y: nodePos[i * 3 + 1],
                z: nodePos[i * 3 + 2],
            };
        }
    }

    if (bestNode || nodesOnly) {
        return bestNode;
    }

    const memberIds = payload.memberIds || [];
    const frames = state.views ? state.views.memberFrames : new Float32Array(0);
    let bestMember = null;
    let bestMemDist = 11;

    for (let i = 0; i < memberIds.length; i++) {
        const o = i * 15;
        const a = projectToScreen(state, frames[o], frames[o + 1], frames[o + 2]);
        const b = projectToScreen(state, frames[o + 3], frames[o + 4], frames[o + 5]);
        if ((a.ndcZ < -1 && b.ndcZ < -1) || (a.ndcZ > 1 && b.ndcZ > 1)) continue;
        const d = distToSegment2D(localX, localY, a.x, a.y, b.x, b.y);
        if (d <= bestMemDist) {
            bestMemDist = d;
            bestMember = { kind: "member", id: memberIds[i] };
        }
    }

    return bestMember;
}

function computeSnappedWorkplanePoint(state, clientX, clientY) {
    const rect = state.containerEl.getBoundingClientRect();
    const localX = clientX - rect.left;
    const localY = clientY - rect.top;

    // Priority snap to existing nodes within 15px
    const snappedNode = pickNearestEntity(state, localX, localY, true, 15);
    if (snappedNode) {
        return {
            x: snappedNode.x,
            y: snappedNode.y,
            z: snappedNode.z,
            nodeId: snappedNode.id,
        };
    }

    const ndcX = (localX / Math.max(1, rect.width)) * 2 - 1;
    const ndcY = -(localY / Math.max(1, rect.height)) * 2 + 1;

    state.raycaster.setFromCamera(new THREE.Vector2(ndcX, ndcY), state.activeCamera);

    const view = getEffectiveView(state);
    let plane;
    if (view === "YZ") {
        plane = new THREE.Plane(new THREE.Vector3(1, 0, 0), 0);
    } else if (view === "XZ" || view === "Iso") {
        plane = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);
    } else {
        plane = new THREE.Plane(new THREE.Vector3(0, 0, 1), 0);
    }

    const hit = new THREE.Vector3();
    if (!state.raycaster.ray.intersectPlane(plane, hit)) {
        return null;
    }

    const payload = state.payload;
    const is2DLocked = !!(payload && payload.is2DLocked);
    const snapToGrid = payload ? !!payload.snapToGrid : true;
    const spacing = Math.max(1e-4, payload?.gridSpacingMeters || 1.0);

    let x = hit.x;
    let y = hit.y;
    let z = is2DLocked ? 0.0 : hit.z;

    if (snapToGrid) {
        x = Math.round(x / spacing) * spacing;
        y = Math.round(y / spacing) * spacing;
        z = is2DLocked ? 0.0 : Math.round(z / spacing) * spacing;
    }

    const clean = (v) => (Math.abs(v) < 1e-10 ? 0.0 : v);
    return { x: clean(x), y: clean(y), z: clean(z), nodeId: null };
}

function updateDrawPreviewVisual(state, snapPt) {
    disposeObjectTree(state.previewGroup);
    if (!snapPt || (state.toolMode !== "DrawNode" && state.toolMode !== "DrawMember")) {
        return;
    }

    const theme = state.theme;
    const diag = Math.max(1.0, state.payload?.diagonalMeters || 14.0);
    const r = Math.max(0.08, Math.min(0.28, diag * 0.012));
    const snapColor = snapPt.nodeId ? theme.success : theme.accentHover;

    const ringGeom = new THREE.RingGeometry(r * 0.9, r * 1.45, 20);
    const ringMat = new THREE.MeshBasicMaterial({
        color: snapColor,
        side: THREE.DoubleSide,
        depthTest: false,
    });
    const ring = new THREE.Mesh(ringGeom, ringMat);
    ring.position.set(snapPt.x, snapPt.y, snapPt.z);
    ring.quaternion.copy(state.activeCamera.quaternion);
    ring.renderOrder = 30;
    state.previewGroup.add(ring);

    if (state.toolMode === "DrawMember" && state.pendingDrawStart) {
        const s = state.pendingDrawStart;
        const lineGeom = new THREE.BufferGeometry();
        lineGeom.setAttribute(
            "position",
            new THREE.Float32BufferAttribute([s.x, s.y, s.z, snapPt.x, snapPt.y, snapPt.z], 3)
        );
        const lineMat = new THREE.LineBasicMaterial({
            color: theme.warning,
            depthTest: false,
        });
        const rubberBand = new THREE.Line(lineGeom, lineMat);
        rubberBand.renderOrder = 29;
        state.previewGroup.add(rubberBand);

        const startMarker = new THREE.Mesh(
            new THREE.SphereGeometry(r * 0.85, 12, 10),
            new THREE.MeshBasicMaterial({ color: theme.warning, depthTest: false })
        );
        startMarker.position.set(s.x, s.y, s.z);
        startMarker.renderOrder = 30;
        state.previewGroup.add(startMarker);
    }
}

export function mountViewport(containerEl, dotNetRef) {
    disposeViewport(containerEl);
    if (!containerEl || !dotNetRef) {
        return false;
    }

    const theme = readThemePalette(containerEl);
    const width = Math.max(100, containerEl.clientWidth || 640);
    const height = Math.max(100, containerEl.clientHeight || 420);

    let renderer = null;
    try {
        renderer = new THREE.WebGLRenderer({
            antialias: true,
            powerPreference: "high-performance",
        });
        renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
        renderer.setSize(width, height, false);
        renderer.outputColorSpace = THREE.SRGBColorSpace;
        renderer.domElement.style.width = "100%";
        renderer.domElement.style.height = "100%";
        renderer.domElement.style.display = "block";
        renderer.domElement.setAttribute("aria-label", "Interactive Three.js FEA WebGL canvas");
        containerEl.innerHTML = "";
        containerEl.appendChild(renderer.domElement);
    } catch {
        // Headless/no-WebGL fallback keeps container non-crashing
        renderer = null;
    }

    const scene = new THREE.Scene();
    scene.background = theme.bgPrimary;

    const ambient = new THREE.AmbientLight(0xffffff, 0.72);
    const keyLight = new THREE.DirectionalLight(0xffffff, 0.85);
    keyLight.position.set(18, 28, 22);
    const fillLight = new THREE.DirectionalLight(0xffffff, 0.35);
    fillLight.position.set(-16, -12, -18);
    scene.add(ambient, keyLight, fillLight);

    const gridGroup = new THREE.Group();
    const modelGroup = new THREE.Group();
    const overlayGroup = new THREE.Group();
    const labelGroup = new THREE.Group();
    const previewGroup = new THREE.Group();
    scene.add(gridGroup, modelGroup, overlayGroup, labelGroup, previewGroup);

    const aspect = width / height;
    const perspCamera = new THREE.PerspectiveCamera(45, aspect, 0.05, 5000);
    perspCamera.position.set(14, 10, 18);

    const orthoHalfHeight = 8;
    const orthoCamera = new THREE.OrthographicCamera(
        -orthoHalfHeight * aspect,
        orthoHalfHeight * aspect,
        orthoHalfHeight,
        -orthoHalfHeight,
        0.05,
        5000
    );
    orthoCamera.position.set(0, 0, 50);

    const domTarget = renderer ? renderer.domElement : containerEl;
    const controls = new OrbitControls(orthoCamera, domTarget);
    controls.enableDamping = true;
    controls.dampingFactor = 0.1;
    controls.zoomToCursor = true;
    controls.screenSpacePanning = true;

    const state = {
        containerEl,
        dotNetRef,
        renderer,
        scene,
        perspCamera,
        orthoCamera,
        activeCamera: orthoCamera,
        orthoHalfHeight,
        controls,
        raycaster: new THREE.Raycaster(),
        theme,
        width,
        height,
        gridGroup,
        modelGroup,
        overlayGroup,
        labelGroup,
        previewGroup,
        nodeMeshes: new Map(),
        memberCenterMeshes: new Map(),
        memberExtrudedMeshes: new Map(),
        shellMesh: null,
        shellTriToShellId: [],
        shellHighlightGroup: null,
        modeAnimBuffers: [],
        animateModeShape: true,
        modeAnimationSpeed: 1.0,
        selectedShellId: null,
        sectionGeometryCache: new Map(),
        fallbackSectionGeom: null,
        payload: null,
        views: null,
        requestedView: "Iso",
        toolMode: "Select",
        selectedNodeId: null,
        selectedMemberId: null,
        hoveredNodeId: null,
        hoveredMemberId: null,
        pendingDrawStart: null,
        pointerDownPos: null,
        rafId: 0,
        disposed: false,
        hadNodesBefore: false,
    };

    const animate = () => {
        if (state.disposed) {
            return;
        }
        state.rafId = requestAnimationFrame(animate);

        if (state.modeAnimBuffers && state.modeAnimBuffers.length > 0) {
            const phase = state.animateModeShape
                ? Math.sin(performance.now() * 0.001 * state.modeAnimationSpeed * Math.PI * 2.0)
                : 1.0;
            for (const buf of state.modeAnimBuffers) {
                const base = buf.base;
                const delta = buf.delta;
                const work = buf.working;
                for (let i = 0; i < work.length; i++) {
                    work[i] = base[i] + phase * delta[i];
                }
                buf.attr.needsUpdate = true;
            }
        }

        controls.update();
        if (renderer) {
            renderer.render(scene, state.activeCamera);
        }
    };
    animate();

    const resizeObserver = new ResizeObserver((entries) => {
        if (state.disposed) return;
        const entry = entries[0];
        if (!entry) return;
        const w = Math.max(64, Math.floor(entry.contentRect.width));
        const h = Math.max(64, Math.floor(entry.contentRect.height));
        if (w === state.width && h === state.height) return;
        state.width = w;
        state.height = h;
        const newAspect = w / h;
        state.perspCamera.aspect = newAspect;
        state.perspCamera.updateProjectionMatrix();
        updateOrthoFrustum(state, state.orthoHalfHeight, newAspect);
        if (state.renderer) {
            state.renderer.setSize(w, h, false);
        }
    });
    resizeObserver.observe(containerEl);

    // Watch root theme class/style changes at runtime
    const themeObserver = new MutationObserver(() => {
        if (!state.disposed) {
            refreshTheme(containerEl);
        }
    });
    themeObserver.observe(document.documentElement, {
        attributes: true,
        attributeFilter: ["class", "style", "data-theme"],
    });

    const onPointerDown = (e) => {
        if (e.button !== 0) return;
        state.pointerDownPos = { x: e.clientX, y: e.clientY };
    };

    const onPointerMove = (e) => {
        const rect = containerEl.getBoundingClientRect();
        const localX = e.clientX - rect.left;
        const localY = e.clientY - rect.top;

        if (state.toolMode === "DrawNode" || state.toolMode === "DrawMember") {
            const snap = computeSnappedWorkplanePoint(state, e.clientX, e.clientY);
            updateDrawPreviewVisual(state, snap);
            if (snap) {
                const start = state.pendingDrawStart;
                const segLen = start
                    ? Math.hypot(snap.x - start.x, snap.y - start.y, snap.z - start.z)
                    : 0;
                dotNetRef.invokeMethodAsync(
                    "HandleViewportCursorMoveAsync",
                    snap.x,
                    snap.y,
                    snap.z,
                    snap.nodeId,
                    segLen
                );
            }
            return;
        }

        if (state.toolMode === "Select") {
            const hit = pickNearestEntity(state, localX, localY, false);
            const nextHovNode = hit && hit.kind === "node" ? hit.id : null;
            const nextHovMember = hit && hit.kind === "member" ? hit.id : null;
            if (nextHovNode !== state.hoveredNodeId || nextHovMember !== state.hoveredMemberId) {
                state.hoveredNodeId = nextHovNode;
                state.hoveredMemberId = nextHovMember;
                domTarget.style.cursor = hit ? "pointer" : "grab";
                applySelectionHighlights(state);
            }
        }
    };

    const onPointerUp = async (e) => {
        if (e.button === 2 && (state.toolMode === "DrawMember" || state.toolMode === "DrawNode")) {
            // Right-click cancels active member draw chain cleanly
            if (state.pendingDrawStart) {
                state.pendingDrawStart = null;
                disposeObjectTree(state.previewGroup);
                dotNetRef.invokeMethodAsync("HandleViewportDrawCancelledAsync");
            }
            return;
        }

        if (e.button !== 0 || !state.pointerDownPos) {
            return;
        }

        const moved = Math.hypot(e.clientX - state.pointerDownPos.x, e.clientY - state.pointerDownPos.y);
        state.pointerDownPos = null;
        if (moved > 5) {
            return;
        }

        const rect = containerEl.getBoundingClientRect();
        const localX = e.clientX - rect.left;
        const localY = e.clientY - rect.top;

        if (state.toolMode === "Select") {
            const hit = pickNearestEntity(state, localX, localY, false);
            if (hit && hit.kind === "node") {
                await dotNetRef.invokeMethodAsync("HandleViewportNodePickedAsync", hit.id);
            } else if (hit && hit.kind === "member") {
                await dotNetRef.invokeMethodAsync("HandleViewportMemberPickedAsync", hit.id);
            } else if (state.shellMesh && state.shellTriToShellId.length > 0) {
                const ndcX = (localX / Math.max(1, state.width)) * 2 - 1;
                const ndcY = -(localY / Math.max(1, state.height)) * 2 + 1;
                state.raycaster.setFromCamera({ x: ndcX, y: ndcY }, state.activeCamera);
                const shHits = state.raycaster.intersectObject(state.shellMesh, false);
                if (shHits && shHits.length > 0 && shHits[0].faceIndex !== undefined) {
                    const sid = state.shellTriToShellId[shHits[0].faceIndex];
                    if (sid) {
                        await dotNetRef.invokeMethodAsync("HandleViewportShellPickedAsync", sid);
                    } else {
                        await dotNetRef.invokeMethodAsync("HandleViewportSelectionClearedAsync");
                    }
                } else {
                    await dotNetRef.invokeMethodAsync("HandleViewportSelectionClearedAsync");
                }
            } else {
                await dotNetRef.invokeMethodAsync("HandleViewportSelectionClearedAsync");
            }
        } else if (state.toolMode === "DrawNode") {
            const snap = computeSnappedWorkplanePoint(state, e.clientX, e.clientY);
            if (snap) {
                await dotNetRef.invokeMethodAsync(
                    "HandleViewportDrawNodeAsync",
                    snap.x,
                    snap.y,
                    snap.z,
                    snap.nodeId
                );
            }
        } else if (state.toolMode === "DrawMember") {
            const snap = computeSnappedWorkplanePoint(state, e.clientX, e.clientY);
            if (!snap) return;

            if (!state.pendingDrawStart) {
                state.pendingDrawStart = snap;
                updateDrawPreviewVisual(state, snap);
                await dotNetRef.invokeMethodAsync(
                    "HandleViewportMemberStartAsync",
                    snap.x,
                    snap.y,
                    snap.z,
                    snap.nodeId
                );
            } else {
                const s = state.pendingDrawStart;
                const dist = Math.hypot(snap.x - s.x, snap.y - s.y, snap.z - s.z);
                if (dist <= 1e-5) {
                    return;
                }
                const createdEndId = await dotNetRef.invokeMethodAsync(
                    "HandleViewportDrawMemberAsync",
                    s.nodeId,
                    s.x,
                    s.y,
                    s.z,
                    snap.nodeId,
                    snap.x,
                    snap.y,
                    snap.z
                );
                // Chain continuous member drawing from the newly placed/picked J-node
                state.pendingDrawStart = {
                    x: snap.x,
                    y: snap.y,
                    z: snap.z,
                    nodeId: createdEndId || snap.nodeId,
                };
                updateDrawPreviewVisual(state, snap);
            }
        }
    };

    const onContextMenu = (e) => {
        if (state.toolMode === "DrawMember" || state.toolMode === "DrawNode") {
            e.preventDefault();
        }
    };

    const onKeyDown = (e) => {
        if (e.key === "Escape" && state.pendingDrawStart) {
            state.pendingDrawStart = null;
            disposeObjectTree(state.previewGroup);
            dotNetRef.invokeMethodAsync("HandleViewportDrawCancelledAsync");
        }
    };

    // Drag-and-drop structural model loading (.sfea.json, .s2k, $2k, .r3d, .r2d, .std) across the viewport host
    const dropTarget = containerEl.closest(".ez-viewport-host") || containerEl;
    let dragDepth = 0;

    const isSupportedDropFile = (name) => {
        const lower = (name || "").toLowerCase();
        return lower.endsWith(".sfea.json") ||
            lower.endsWith(".json") ||
            lower.endsWith(".s2k") ||
            lower.endsWith(".$2k") ||
            lower.endsWith("$2k") ||
            lower.endsWith(".r3d") ||
            lower.endsWith(".r2d") ||
            lower.endsWith(".std");
    };

    const hasFileDrag = (e) =>
        e.dataTransfer && Array.from(e.dataTransfer.types || []).includes("Files");

    const onDragEnter = (e) => {
        if (!hasFileDrag(e)) return;
        e.preventDefault();
        dragDepth++;
        if (dragDepth === 1) {
            dotNetRef.invokeMethodAsync("HandleViewportDragStateAsync", true);
        }
    };

    const onDragOver = (e) => {
        if (!hasFileDrag(e)) return;
        e.preventDefault();
        e.dataTransfer.dropEffect = "copy";
    };

    const onDragLeave = (e) => {
        if (!hasFileDrag(e)) return;
        e.preventDefault();
        dragDepth = Math.max(0, dragDepth - 1);
        if (dragDepth === 0) {
            dotNetRef.invokeMethodAsync("HandleViewportDragStateAsync", false);
        }
    };

    const onDrop = async (e) => {
        e.preventDefault();
        dragDepth = 0;
        await dotNetRef.invokeMethodAsync("HandleViewportDragStateAsync", false);

        const files = e.dataTransfer?.files;
        if (!files || files.length === 0) {
            return;
        }

        const file = files[0];
        if (!isSupportedDropFile(file.name)) {
            await dotNetRef.invokeMethodAsync(
                "HandleViewportDropErrorAsync",
                `Unsupported dropped file '${file.name}'. Drop a .sfea.json, .s2k, $2k, .r3d, .r2d, or .std model file.`
            );
            return;
        }

        try {
            const text = await file.text();
            await dotNetRef.invokeMethodAsync("HandleViewportFileDropAsync", file.name, text);
        } catch (err) {
            await dotNetRef.invokeMethodAsync(
                "HandleViewportDropErrorAsync",
                `Failed reading '${file.name}': ${err?.message || err}`
            );
        }
    };

    domTarget.addEventListener("pointerdown", onPointerDown);
    domTarget.addEventListener("pointermove", onPointerMove);
    window.addEventListener("pointerup", onPointerUp);
    domTarget.addEventListener("contextmenu", onContextMenu);
    window.addEventListener("keydown", onKeyDown);
    dropTarget.addEventListener("dragenter", onDragEnter);
    dropTarget.addEventListener("dragover", onDragOver);
    dropTarget.addEventListener("dragleave", onDragLeave);
    dropTarget.addEventListener("drop", onDrop);

    state.cleanup = () => {
        state.disposed = true;
        if (state.rafId) cancelAnimationFrame(state.rafId);
        resizeObserver.disconnect();
        themeObserver.disconnect();
        domTarget.removeEventListener("pointerdown", onPointerDown);
        domTarget.removeEventListener("pointermove", onPointerMove);
        window.removeEventListener("pointerup", onPointerUp);
        domTarget.removeEventListener("contextmenu", onContextMenu);
        window.removeEventListener("keydown", onKeyDown);
        dropTarget.removeEventListener("dragenter", onDragEnter);
        dropTarget.removeEventListener("dragover", onDragOver);
        dropTarget.removeEventListener("dragleave", onDragLeave);
        dropTarget.removeEventListener("drop", onDrop);
        disposeObjectTree(gridGroup);
        disposeObjectTree(modelGroup);
        disposeObjectTree(overlayGroup);
        disposeObjectTree(labelGroup);
        disposeObjectTree(previewGroup);
        clearSectionCache(state);
        controls.dispose();
        if (renderer) {
            renderer.dispose();
        }
    };

    viewportInstances.set(containerEl, state);
    return !!renderer;
}

export function updateScene(containerEl, payload, packedBytes, resetCamera = false) {
    const state = viewportInstances.get(containerEl);
    if (!state || state.disposed) {
        return;
    }

    const was2D = !!(state.payload && state.payload.is2DLocked);
    const hasNodesNow = !!(payload && payload.nodeIds && payload.nodeIds.length > 0);
    const firstModelLoad = !state.hadNodesBefore && hasNodesNow;
    state.hadNodesBefore = hasNodesNow;

    state.payload = payload;
    state.views = unpackBufferViews(payload, packedBytes);
    state.theme = readThemePalette(containerEl);
    state.scene.background = state.theme.bgPrimary;

    buildGridGroup(state);
    rebuildSceneMeshes(state);

    const switched2D = was2D !== !!(payload && payload.is2DLocked);
    configureCameraAndControls(state, resetCamera || firstModelLoad || switched2D);
}

export function setSelection(containerEl, selectedNodeId, selectedMemberId, selectedShellId) {
    const state = viewportInstances.get(containerEl);
    if (!state || state.disposed) {
        return;
    }

    state.selectedNodeId = selectedNodeId || null;
    state.selectedMemberId = selectedMemberId || null;
    state.selectedShellId = selectedShellId || null;
    applySelectionHighlights(state);
}

export function setModeAnimation(containerEl, animate, speed) {
    const state = viewportInstances.get(containerEl);
    if (!state || state.disposed) {
        return;
    }

    state.animateModeShape = animate !== false;
    state.modeAnimationSpeed = (typeof speed === "number" && Number.isFinite(speed) && speed > 0) ? speed : 1.0;
}

export function setCameraView(containerEl, viewName) {
    const state = viewportInstances.get(containerEl);
    if (!state || state.disposed) {
        return;
    }

    state.requestedView = viewName || "Iso";
    buildGridGroup(state);
    configureCameraAndControls(state, true);
}

export function setToolMode(containerEl, toolMode) {
    const state = viewportInstances.get(containerEl);
    if (!state || state.disposed) {
        return;
    }

    state.toolMode = toolMode || "Select";
    state.pendingDrawStart = null;
    disposeObjectTree(state.previewGroup);

    const domTarget = state.renderer ? state.renderer.domElement : containerEl;
    if (state.toolMode === "DrawNode" || state.toolMode === "DrawMember") {
        domTarget.style.cursor = "crosshair";
    } else if (state.toolMode === "Pan") {
        domTarget.style.cursor = "move";
    } else {
        domTarget.style.cursor = "grab";
    }

    configureCameraAndControls(state, false);
}

export function fitToView(containerEl) {
    const state = viewportInstances.get(containerEl);
    if (!state || state.disposed) {
        return;
    }

    fitCameraToBounds(state);
}

export function refreshTheme(containerEl) {
    const state = viewportInstances.get(containerEl);
    if (!state || state.disposed) {
        return;
    }

    state.theme = readThemePalette(containerEl);
    state.scene.background = state.theme.bgPrimary;
    buildGridGroup(state);
    rebuildSceneMeshes(state);
    if (state.renderer) {
        state.renderer.render(state.scene, state.activeCamera);
    }
}

export function disposeViewport(containerEl) {
    if (!containerEl) {
        return;
    }

    const existing = viewportInstances.get(containerEl);
    if (existing) {
        existing.cleanup();
        viewportInstances.delete(containerEl);
    }
}
