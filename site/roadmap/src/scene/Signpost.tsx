import { useFrame, useThree } from '@react-three/fiber';
import { useMemo, useRef } from 'react';
import * as THREE from 'three';
import { facingPitch, facingYaw, turnToward } from './billboard';
import { signTexture } from './paint';
import { boardCentreHeight, boardSize } from './sizes';
import { walk } from '../state/walk';

type Props = {
  index: number;
  place: THREE.Vector3;
  yaw: number;
  eyebrow: string;
  title: string;
  line: string;
  tall?: boolean;
};

/**
 * A signpost beside the road: a pole planted in the ground and a paper board that turns on its
 * Y axis to face the camera each frame, with a light lerp so it never snaps, and tilts up to it so
 * the text reads square. The pole stays planted and stops under the board; only the board turns. Text stays upright and readable from the road at every stop.
 */
export function Signpost({ index, place, yaw, eyebrow, title, line, tall = false }: Props) {
  const texture = useMemo(() => signTexture(eyebrow, title, line), [eyebrow, title, line]);
  const kind = tall ? 'tall' : 'board';
  const { width: panel, height } = boardSize(kind);
  const centre = place.y + boardCentreHeight(kind);
  const poleHeight = centre - height / 2 + 0.06;
  const board = useRef<THREE.Group>(null!);
  const planted = useRef<THREE.Group>(null!);
  const { camera } = useThree();
  const current = useRef(yaw);

  useFrame((_, delta) => {
    if (!board.current) return;
    // Signs that sit in the way of the one being read are hidden; they come back while walking.
    planted.current.visible = !walk.hidden.has(index);
    // World position of the board centre, so the angle to the camera is correct even though
    // the pole group sits at place.x/place.z.
    const goal = facingYaw(place.x, place.z, camera.position.x, camera.position.z);
    current.current = turnToward(current.current, goal, delta);
    board.current.rotation.y = current.current;
    board.current.rotation.x = facingPitch(
      camera.position.y - centre,
      Math.hypot(camera.position.x - place.x, camera.position.z - place.z),
    );
  });

  return (
    <group ref={planted} position={[place.x, 0, place.z]}>
      {/* The pole stays planted: it never turns. */}
      <mesh position={[0, poleHeight / 2, -0.06]} castShadow>
        <cylinderGeometry args={[0.05, 0.06, poleHeight, 8]} />
        <meshStandardMaterial color="#8a8578" roughness={0.9} />
      </mesh>
      {/* The board turns on Y, then tilts, to face the camera. */}
      <group ref={board} position={[0, centre, 0]} rotation={[0, yaw, 0, 'YXZ']}>
        <mesh position={[0, 0, -0.03]} castShadow>
          <boxGeometry args={[panel + 0.05, height + 0.05, 0.04]} />
          <meshStandardMaterial color="#0f1b2b" roughness={0.8} />
        </mesh>
        <mesh position={[0, 0, 0.01]}>
          <planeGeometry args={[panel, height]} />
          <meshBasicMaterial map={texture} side={THREE.DoubleSide} toneMapped={false} />
        </mesh>
      </group>
    </group>
  );
}
