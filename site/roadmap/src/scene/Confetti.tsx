import { useFrame } from '@react-three/fiber';
import { useEffect, useMemo, useRef } from 'react';
import * as THREE from 'three';
import { walk } from '../state/walk';

type Props = {
  place: THREE.Vector3;
  count: number;
};

const PIECES = 320;
const DURATION = 2.5;
const PALETTE = ['#1f6b4f', '#f7e8c8', '#0f1b2b', '#3fcf9f', '#ffcf8a', '#e9e4d2'];

type Piece = {
  pos: THREE.Vector3;
  vel: THREE.Vector3;
  rot: THREE.Euler;
  spin: THREE.Vector3;
  color: THREE.Color;
};

/**
 * A burst of confetti in the site palette when the walker reaches the finish arch.
 * Instanced meshes, under 400 pieces, 2.5 seconds, plays once per visit.
 * A replay button on the info panel re-triggers it through walk.celebrate().
 */
export function Confetti({ place, count }: Props) {
  const mesh = useRef<THREE.InstancedMesh>(null!);
  const active = useRef(false);
  const elapsed = useRef(0);
  const lastIndex = useRef(-1);
  const dummy = useMemo(() => new THREE.Object3D(), []);

  const pieces = useMemo<Piece[]>(() => {
    const rng = mulberry32(0x7b);
    return Array.from({ length: PIECES }, () => {
      const angle = rng() * Math.PI * 2;
      const speed = 2.5 + rng() * 4.5;
      return {
        pos: new THREE.Vector3(0, 0, 0),
        vel: new THREE.Vector3(
          Math.cos(angle) * speed * 0.6,
          4 + rng() * 5,
          Math.sin(angle) * speed * 0.6,
        ),
        rot: new THREE.Euler(rng() * Math.PI, rng() * Math.PI, rng() * Math.PI),
        spin: new THREE.Vector3((rng() - 0.5) * 12, (rng() - 0.5) * 12, (rng() - 0.5) * 12),
        color: new THREE.Color(PALETTE[Math.floor(rng() * PALETTE.length)]),
      };
    });
  }, []);

  // Set per-instance colours once the mesh exists: a render-phase memo runs before the ref
  // attaches, which left every piece the material's default dark instead of the palette.
  useEffect(() => {
    if (!mesh.current) return;
    pieces.forEach((piece, i) => mesh.current.setColorAt(i, piece.color));
    if (mesh.current.instanceColor) mesh.current.instanceColor.needsUpdate = true;
  }, [pieces]);

  useFrame((_, delta) => {
    if (!mesh.current) return;
    const step = Math.min(delta, 0.1);
    const arrived = walk.settled && walk.index === count - 1;

    // Trigger once when the walker first settles at the destination.
    if (arrived && lastIndex.current !== walk.index) {
      lastIndex.current = walk.index;
      if (walk.consumeCelebration()) {
        active.current = true;
        elapsed.current = 0;
        pieces.forEach((piece) => {
          piece.pos.set(0, 3.4, 0);
        });
      }
    }
    // Leaving the destination rearms the trigger for the next visit.
    if (!arrived && lastIndex.current === count - 1) {
      lastIndex.current = -1;
    }

    if (!active.current) {
      mesh.current.count = 0;
      return;
    }

    elapsed.current += step;
    const t = elapsed.current;
    if (t > DURATION) {
      active.current = false;
      mesh.current.count = 0;
      return;
    }

    mesh.current.count = PIECES;
    const drag = Math.exp(-1.8 * step);
    pieces.forEach((piece, i) => {
      piece.vel.y -= 9.8 * step;
      piece.vel.multiplyScalar(drag);
      piece.pos.addScaledVector(piece.vel, step);
      piece.rot.x += piece.spin.x * step;
      piece.rot.y += piece.spin.y * step;
      piece.rot.z += piece.spin.z * step;
      // Fade out over the last 0.6s by shrinking.
      const fade = t > DURATION - 0.6 ? Math.max(0, (DURATION - t) / 0.6) : 1;
      dummy.position.copy(piece.pos);
      dummy.rotation.copy(piece.rot);
      dummy.scale.setScalar(fade);
      dummy.updateMatrix();
      mesh.current.setMatrixAt(i, dummy.matrix);
    });
    mesh.current.instanceMatrix.needsUpdate = true;
  });

  return (
    <group position={[place.x, place.y, place.z]}>
      <instancedMesh ref={mesh} args={[undefined, undefined, PIECES]} castShadow={false}>
        <planeGeometry args={[0.08, 0.14]} />
        {/* No vertexColors: setColorAt drives instanceColor on its own, and vertexColors with no
            geometry color attribute reads black and multiplies every piece to black. */}
        <meshBasicMaterial side={THREE.DoubleSide} toneMapped={false} />
      </instancedMesh>
    </group>
  );
}

/** A tiny seeded PRNG so the confetti pattern is stable across frames and tests. */
function mulberry32(seed: number) {
  let a = seed;
  return () => {
    a |= 0;
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
