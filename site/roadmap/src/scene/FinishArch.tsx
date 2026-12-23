import { useFrame, useThree } from '@react-three/fiber';
import { useMemo, useRef } from 'react';
import * as THREE from 'three';
import type { Stop } from '../data/stops';
import { walk } from '../state/walk';
import { facingPitch, facingYaw, turnToward } from './billboard';
import { archTexture } from './paint';
import { BANNER_POST_HEIGHT, BANNER_SPAN, boardCentreHeight, boardSize } from './sizes';

type Props = {
  place: THREE.Vector3;
  count: number;
  title: string;
  line: string;
  reached: boolean;
};

/** The destination celebrates only once the owner has marked it reached. */
export function celebrates(stop: Pick<Stop, 'kind' | 'destination'>): boolean {
  return stop.kind === 'destination' && stop.destination?.reached === true;
}

/**
 * R8 Phase C: the arch shows only once the walker reaches one of the last two stops,
 * so it never appears from a middle stop. Pure, so the visibility rule is testable
 * without a WebGL canvas.
 */
export function archVisible(index: number, count: number): boolean {
  return index >= count - 2;
}

/**
 * The finish arch at the end of the road: two posts, a banner that names the goal,
 * and a warm light that rises only once the owner has marked the goal reached. The arch faces back down the road so the
 * walker walks through it. R8 Phase C: hidden until the walker reaches the last two stops, so it
 * never shows from a middle stop.
 */
export function FinishArch({ place, count, title, line, reached }: Props) {
  const texture = useMemo(() => archTexture(title, line), [title, line]);
  const lamp = useRef<THREE.PointLight>(null);
  const banner = useRef<THREE.Mesh>(null);
  const hang = useRef<THREE.Group>(null);
  const group = useRef<THREE.Group>(null);
  const glow = useRef(0);
  const turn = useRef(0);
  const { camera } = useThree();

  useFrame((_, delta) => {
    const step = Math.min(delta, 0.1);
    // R8 Phase C: the arch stays hidden until the walker is at one of the last two stops.
    const nearEnd = archVisible(walk.index, count);
    if (group.current) group.current.visible = nearEnd;
    if (!nearEnd) return;
    // The banner turns on Y to face the camera, the same way the boards do.
    if (group.current) {
      const goal = facingYaw(place.x, place.z, camera.position.x, camera.position.z);
      turn.current = turnToward(turn.current, goal, delta);
      group.current.rotation.y = turn.current;
      if (hang.current) {
        hang.current.rotation.x = facingPitch(
          camera.position.y - (place.y + boardCentreHeight('banner')),
          Math.hypot(camera.position.x - place.x, camera.position.z - place.z),
        );
      }
    }
    const arrived = reached && walk.settled && walk.index === count - 1;
    const goal = arrived ? 1 : 0.15;
    glow.current += (goal - glow.current) * (1 - Math.exp(-2.6 * step));
    if (lamp.current) lamp.current.intensity = glow.current * 120;
    if (banner.current) {
      const material = banner.current.material as THREE.MeshStandardMaterial;
      material.emissiveIntensity = glow.current * 1.4;
    }
  });

  const postH = BANNER_POST_HEIGHT;
  const span = BANNER_SPAN;
  const bannerSize = boardSize('banner');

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
      <group ref={hang} position={[0, boardCentreHeight('banner'), 0]}>
        <mesh ref={banner} castShadow>
          <boxGeometry args={[bannerSize.width, bannerSize.height, 0.08]} />
          <meshStandardMaterial
            color="#0f1b2b"
            emissive="#ffcf8a"
            emissiveIntensity={0.15}
            roughness={0.7}
          />
        </mesh>
        <mesh position={[0, 0, 0.05]}>
          <planeGeometry args={[bannerSize.width - 0.2, bannerSize.height - 0.15]} />
          <meshBasicMaterial map={texture} side={THREE.DoubleSide} toneMapped={false} />
        </mesh>
      </group>
      {/* The warm lamp that rises on arrival */}
      <pointLight ref={lamp} position={[0, postH + 0.8, 0.8]} intensity={18} distance={30} decay={2} color="#ffd9a0" />
      {reached && (
        <mesh position={[0, postH + 1.1, 0]}>
          <sphereGeometry args={[0.12, 12, 12]} />
          <meshStandardMaterial color="#f7e8c8" emissive="#ffcf8a" emissiveIntensity={0.3} roughness={0.4} />
        </mesh>
      )}
    </group>
  );
}
