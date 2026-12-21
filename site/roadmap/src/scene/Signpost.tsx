import { useMemo } from 'react';
import * as THREE from 'three';
import { signTexture } from './paint';

type Props = {
  place: THREE.Vector3;
  yaw: number;
  eyebrow: string;
  title: string;
  tall?: boolean;
};

/** A signpost beside the road: a pole and a paper board, read head on from the road. */
export function Signpost({ place, yaw, eyebrow, title, tall = false }: Props) {
  const texture = useMemo(() => signTexture(eyebrow, title), [eyebrow, title]);
  const panel = tall ? 2.6 : 2.2;
  const height = (panel * 260) / 320;
  const centre = place.y + 0.42 + height / 2;
  const poleHeight = centre + height / 2;
  return (
    <group position={[place.x, 0, place.z]} rotation={[0, yaw, 0]}>
      <mesh position={[0, poleHeight / 2, -0.13]} castShadow>
        <cylinderGeometry args={[0.05, 0.06, poleHeight, 8]} />
        <meshStandardMaterial color="#8a8578" roughness={0.9} />
      </mesh>
      <mesh position={[0, centre, -0.06]} castShadow>
        <boxGeometry args={[panel + 0.05, height + 0.05, 0.04]} />
        <meshStandardMaterial color="#0f1b2b" roughness={0.8} />
      </mesh>
      <mesh position={[0, centre, 0.01]}>
        <planeGeometry args={[panel, height]} />
        <meshBasicMaterial map={texture} side={THREE.DoubleSide} toneMapped={false} />
      </mesh>
    </group>
  );
}
