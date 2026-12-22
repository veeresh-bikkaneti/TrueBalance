import { useFrame, useThree } from '@react-three/fiber';
import { useMemo, useRef } from 'react';
import * as THREE from 'three';
import { facingYaw, turnToward } from './billboard';
import { signTexture } from './paint';

type Props = {
  place: THREE.Vector3;
  yaw: number;
  eyebrow: string;
  title: string;
  tall?: boolean;
};

/**
 * A signpost beside the road: a pole planted in the ground and a paper board that turns on its
 * Y axis to face the camera each frame, with a light lerp so it never snaps. The pole stays
 * planted; only the board turns. Text stays upright and readable from the road at every stop.
 */
export function Signpost({ place, yaw, eyebrow, title, tall = false }: Props) {
  const texture = useMemo(() => signTexture(eyebrow, title), [eyebrow, title]);
  const panel = tall ? 2.6 : 2.2;
  const height = (panel * 260) / 320;
  const centre = place.y + 0.42 + height / 2;
  const poleHeight = centre + height / 2;
  const board = useRef<THREE.Group>(null!);
  const { camera } = useThree();
  const current = useRef(yaw);

  useFrame((_, delta) => {
    if (!board.current) return;
    // World position of the board centre, so the angle to the camera is correct even though
    // the pole group sits at place.x/place.z.
    const goal = facingYaw(place.x, place.z, camera.position.x, camera.position.z);
    current.current = turnToward(current.current, goal, delta);
    board.current.rotation.y = current.current;
  });

  return (
    <group position={[place.x, 0, place.z]}>
      {/* The pole stays planted: it never turns. */}
      <mesh position={[0, poleHeight / 2, -0.13]} castShadow>
        <cylinderGeometry args={[0.05, 0.06, poleHeight, 8]} />
        <meshStandardMaterial color="#8a8578" roughness={0.9} />
      </mesh>
      {/* The board turns on Y to face the camera. */}
      <group ref={board} position={[0, 0, 0]} rotation={[0, yaw, 0]}>
        <mesh position={[0, centre, -0.06]} castShadow>
          <boxGeometry args={[panel + 0.05, height + 0.05, 0.04]} />
          <meshStandardMaterial color="#0f1b2b" roughness={0.8} />
        </mesh>
        <mesh position={[0, centre, 0.01]}>
          <planeGeometry args={[panel, height]} />
          <meshBasicMaterial map={texture} side={THREE.DoubleSide} toneMapped={false} />
        </mesh>
      </group>
    </group>
  );
}
