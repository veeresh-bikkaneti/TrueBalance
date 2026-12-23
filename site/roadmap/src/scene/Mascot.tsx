import { useFrame } from '@react-three/fiber';
import { useRef } from 'react';
import * as THREE from 'three';
import { walk } from '../state/walk';
import { at, boardAt } from './curve';

const COAT = '#1f6b4f';
const TROUSER = '#2b3445';
const SKIN = '#f2c9a0';
const CAP = '#0f1b2b';
const BAG = '#8a5a2b';

const shortAngle = (from: number, to: number) => {
  let delta = (to - from) % (Math.PI * 2);
  if (delta > Math.PI) delta -= Math.PI * 2;
  if (delta < -Math.PI) delta += Math.PI * 2;
  return delta;
};

/** A small walker drawn from simple shapes: coat, cap, satchel, two legs and two arms. */
export function Mascot({ count, celebrates }: { count: number; celebrates: boolean }) {
  const body = useRef<THREE.Group>(null!);
  const torso = useRef<THREE.Mesh>(null!);
  const head = useRef<THREE.Mesh>(null!);
  const legL = useRef<THREE.Mesh>(null!);
  const legR = useRef<THREE.Mesh>(null!);
  const armL = useRef<THREE.Mesh>(null!);
  const armR = useRef<THREE.Mesh>(null!);
  const phase = useRef(0);
  const turn = useRef(0);

  useFrame((state, delta) => {
    const step = Math.min(delta, 0.1);
    const speed = walk.tick(step);
    const { pos, tangent } = at(walk.progress);
    const board = boardAt(walk.index, count);
    const celebrating = celebrates && walk.settled && walk.index === count - 1;

    body.current.position.copy(pos);
    turn.current += (walk.reading - turn.current) * (1 - Math.exp(-3.2 * step));
    const along = Math.atan2(tangent.x, tangent.z);
    body.current.rotation.y = along + shortAngle(along, board.yaw) * turn.current;

    const gait = Math.min(1, speed * 55);
    phase.current += (1.6 + Math.min(16, speed * 90)) * step * (0.15 + gait);
    const swing = Math.sin(phase.current) * 0.62 * gait;

    if (celebrating) {
      // Arms up, a little jump on the spot: the delivery celebration.
      const t = state.clock.elapsedTime;
      const jump = Math.max(0, Math.sin(t * 6)) * 0.22;
      body.current.position.y += jump;
      armL.current.rotation.x = -2.6 + Math.sin(t * 8) * 0.15;
      armR.current.rotation.x = -2.6 + Math.cos(t * 8) * 0.15;
      legL.current.rotation.x = 0;
      legR.current.rotation.x = 0;
      head.current.position.y = 0.98 + jump * 0.3;
    } else {
      legL.current.rotation.x = swing;
      legR.current.rotation.x = -swing;
      armL.current.rotation.x = -swing * 0.8;
      armR.current.rotation.x = swing * 0.8;
      head.current.position.y = 0.98 + Math.abs(Math.sin(phase.current)) * 0.012 * gait;
    }

    const breathe = 1 + Math.sin(state.clock.elapsedTime * 1.9) * 0.018 * (1 - gait);
    torso.current.scale.set(breathe, breathe, breathe);
    body.current.children[0].position.y = 0.36 + Math.abs(Math.sin(phase.current)) * 0.018 * gait;
  });

  return (
    <group ref={body} scale={1.35}>
      <group position={[0, 0.36, 0]}>
        <mesh ref={legL} position={[-0.09, 0, 0]} castShadow>
          <boxGeometry args={[0.08, 0.26, 0.08]} />
          <meshStandardMaterial color={TROUSER} roughness={0.9} />
        </mesh>
        <mesh ref={legR} position={[0.09, 0, 0]} castShadow>
          <boxGeometry args={[0.08, 0.26, 0.08]} />
          <meshStandardMaterial color={TROUSER} roughness={0.9} />
        </mesh>
      </group>
      <mesh ref={torso} position={[0, 0.62, 0]} castShadow>
        <capsuleGeometry args={[0.17, 0.3, 6, 12]} />
        <meshStandardMaterial color={COAT} roughness={0.85} />
      </mesh>
      <mesh position={[0.13, 0.55, 0.09]} rotation={[0, 0, 0.1]} castShadow>
        <boxGeometry args={[0.13, 0.16, 0.06]} />
        <meshStandardMaterial color={BAG} roughness={0.9} />
      </mesh>
      <mesh ref={head} position={[0, 0.98, 0]} castShadow>
        <sphereGeometry args={[0.15, 16, 14]} />
        <meshStandardMaterial color={SKIN} roughness={0.85} />
      </mesh>
      <mesh position={[0, 1.1, 0]} castShadow>
        <cylinderGeometry args={[0.17, 0.17, 0.06, 14]} />
        <meshStandardMaterial color={CAP} roughness={0.8} />
      </mesh>
      <mesh position={[0, 1.07, 0.13]}>
        <boxGeometry args={[0.26, 0.025, 0.12]} />
        <meshStandardMaterial color={CAP} roughness={0.8} />
      </mesh>
      <mesh ref={armL} position={[-0.2, 0.72, 0]} castShadow>
        <boxGeometry args={[0.06, 0.24, 0.06]} />
        <meshStandardMaterial color={COAT} roughness={0.85} />
      </mesh>
      <mesh ref={armR} position={[0.2, 0.72, 0]} castShadow>
        <boxGeometry args={[0.06, 0.24, 0.06]} />
        <meshStandardMaterial color={COAT} roughness={0.85} />
      </mesh>
    </group>
  );
}
