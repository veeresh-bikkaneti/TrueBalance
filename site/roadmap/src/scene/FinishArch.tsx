import { useFrame } from '@react-three/fiber';
import { useMemo, useRef } from 'react';
import * as THREE from 'three';
import { walk } from '../state/walk';
import { archTexture } from './paint';

type Props = {
  place: THREE.Vector3;
  count: number;
};

/**
 * R8 Phase C: the arch shows only once the walker reaches one of the last two stops,
 * so it never appears from a middle stop. Pure, so the visibility rule is testable
 * without a WebGL canvas.
 */
export function archVisible(index: number, count: number): boolean {
  return index >= count - 2;
}

/**
 * The finish arch at the end of the road: two posts, a banner reading "TrueBalance delivered",
 * and a warm light that rises once the walker arrives. The arch faces back down the road so the
 * walker walks through it. R8 Phase C: hidden until the walker reaches the last two stops, so it
 * never shows from a middle stop.
 */
export function FinishArch({ place, count }: Props) {
  const texture = useMemo(() => archTexture(), []);
  const lamp = useRef<THREE.PointLight>(null);
  const banner = useRef<THREE.Mesh>(null);
  const group = useRef<THREE.Group>(null);
  const glow = useRef(0);

  useFrame((_, delta) => {
    const step = Math.min(delta, 0.1);
    // R8 Phase C: the arch stays hidden until the walker is at one of the last two stops.
    const nearEnd = archVisible(walk.index, count);
    if (group.current) group.current.visible = nearEnd;
    if (!nearEnd) return;
    const arrived = walk.settled && walk.index === count - 1;
    const goal = arrived ? 1 : 0.15;
    glow.current += (goal - glow.current) * (1 - Math.exp(-2.6 * step));
    if (lamp.current) lamp.current.intensity = glow.current * 120;
    if (banner.current) {
      const material = banner.current.material as THREE.MeshStandardMaterial;
      material.emissiveIntensity = glow.current * 1.4;
    }
  });

  const postH = 3.2;
  const span = 3.4;

  return (
    <group ref={group} position={[place.x, place.y, place.z]} visible={false}>
      {/* Two posts */}
      {[-span / 2, span / 2].map((x) => (
        <mesh key={x} position={[x, postH / 2, 0]} castShadow>
          <cylinderGeometry args={[0.08, 0.1, postH, 10]} />
          <meshStandardMaterial color="#8a8578" roughness={0.9} />
        </mesh>
      ))}
      {/* The banner across the top */}
      <mesh ref={banner} position={[0, postH + 0.35, 0]} castShadow>
        <boxGeometry args={[span + 0.6, 0.9, 0.08]} />
        <meshStandardMaterial
          color="#0f1b2b"
          emissive="#ffcf8a"
          emissiveIntensity={0.15}
          roughness={0.7}
        />
      </mesh>
      <mesh position={[0, postH + 0.35, 0.05]}>
        <planeGeometry args={[span + 0.4, 0.75]} />
        <meshBasicMaterial map={texture} side={THREE.DoubleSide} toneMapped={false} />
      </mesh>
      {/* The warm lamp that rises on arrival */}
      <pointLight ref={lamp} position={[0, postH + 0.8, 0.8]} intensity={18} distance={30} decay={2} color="#ffd9a0" />
      <mesh position={[0, postH + 0.8, 0.8]}>
        <sphereGeometry args={[0.12, 12, 12]} />
        <meshStandardMaterial color="#f7e8c8" emissive="#ffcf8a" emissiveIntensity={0.3} roughness={0.4} />
      </mesh>
    </group>
  );
}
