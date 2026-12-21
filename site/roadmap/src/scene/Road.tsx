import { useFrame } from '@react-three/fiber';
import { useMemo } from 'react';
import * as THREE from 'three';
import { walk } from '../state/walk';
import { HALF, at, ribbon } from './curve';
import { groundTexture } from './paint';

const SEGMENTS = 320;

export function Road() {
  const surface = useMemo(() => ribbon(0, 1, HALF, 0, SEGMENTS), []);
  const ground = useMemo(() => groundTexture(), []);
  const travelled = useMemo(() => ribbon(0, 0.999, HALF * 0.34, 0.014, SEGMENTS), []);

  const pillars = useMemo(
    () =>
      Array.from({ length: 23 }, (_, i) => at(i / 22)).map(({ pos }) => ({
        position: [pos.x, pos.y / 2, pos.z] as [number, number, number],
        height: pos.y,
      })),
    [],
  );

  const dashes = useMemo(
    () =>
      Array.from({ length: 58 }, (_, i) => at((i + 1) / 60)).map(({ pos, tangent }) =>
        new THREE.Matrix4().compose(
          pos.clone().setY(pos.y + 0.016),
          new THREE.Quaternion().setFromUnitVectors(
            new THREE.Vector3(0, 0, 1),
            tangent.clone().setY(0).normalize(),
          ),
          new THREE.Vector3(1, 1, 1),
        ),
      ),
    [],
  );

  useFrame(() => {
    travelled.setDrawRange(0, Math.max(0, Math.floor(walk.progress * SEGMENTS)) * 6);
  });

  return (
    <group>
      <mesh geometry={surface} receiveShadow>
        <meshStandardMaterial color="#2b3445" roughness={0.88} metalness={0.04} side={THREE.DoubleSide} />
      </mesh>
      <mesh geometry={travelled}>
        <meshStandardMaterial color="#2f6b3a" roughness={0.7} side={THREE.DoubleSide} />
      </mesh>
      {pillars.map((pillar, i) => (
        <mesh key={i} position={pillar.position}>
          <boxGeometry args={[0.26, pillar.height, 0.26]} />
          <meshStandardMaterial color="#b9b2a0" roughness={0.92} />
        </mesh>
      ))}
      {dashes.map((matrix, i) => (
        <mesh key={`dash-${i}`} matrixAutoUpdate={false} matrix={matrix}>
          <boxGeometry args={[0.05, 0.012, 0.3]} />
          <meshStandardMaterial color="#e9e4d2" roughness={0.8} />
        </mesh>
      ))}
      <mesh rotation={[-Math.PI / 2, 0, 0]} position={[0, -0.03, -14]} receiveShadow>
        <planeGeometry args={[220, 220]} />
        <meshStandardMaterial map={ground} roughness={1} />
      </mesh>
    </group>
  );
}
