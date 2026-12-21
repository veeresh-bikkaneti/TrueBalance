import { useFrame, useThree } from '@react-three/fiber';
import { useRef } from 'react';
import * as THREE from 'three';
import { walk } from '../state/walk';
import { at, boardAt } from './curve';

const damp = THREE.MathUtils.damp;

/** Behind the walker on the road, easing across to the board it stops to read. */
export function CameraRig({ count }: { count: number }) {
  const { camera } = useThree();
  const read = useRef(0);
  const look = useRef(new THREE.Vector3(0, 1.2, 0));
  const goal = useRef(new THREE.Vector3());
  const target = useRef(new THREE.Vector3());

  useFrame((_, delta) => {
    const step = Math.min(delta, 0.1);
    const here = at(walk.progress);
    const board = boardAt(walk.index, count);
    read.current += (walk.reading - read.current) * (1 - Math.exp(-3.4 * step));

    goal.current
      .copy(here.pos)
      .addScaledVector(here.tangent, -8.2)
      .addScaledVector(here.side, 1.4)
      .setY(here.pos.y + 4.4);
    target.current.copy(here.pos).addScaledVector(here.tangent, 6).setY(here.pos.y + 0.8);

    // Stand on the road, facing the board square on, so the board sits centred in the frame and
    // nothing of it runs off an edge.
    const facing = new THREE.Vector3().subVectors(board.pos, board.place).setY(0).normalize();
    const sideways = new THREE.Vector3().crossVectors(new THREE.Vector3(0, 1, 0), facing).normalize();
    const across = board.place
      .clone()
      .addScaledVector(facing, 5.4)
      .addScaledVector(sideways, 2.4);
    across.y = board.place.y + 2.3;

    goal.current.lerp(across, read.current);
    target.current.lerp(board.place.clone().setY(board.place.y + 1.45), read.current);

    camera.position.set(
      damp(camera.position.x, goal.current.x, 3.6, step),
      damp(camera.position.y, Math.max(0.9, goal.current.y), 3.6, step),
      damp(camera.position.z, goal.current.z, 3.6, step),
    );
    look.current.set(
      damp(look.current.x, target.current.x, 4.4, step),
      damp(look.current.y, target.current.y, 4.4, step),
      damp(look.current.z, target.current.z, 4.4, step),
    );
    camera.lookAt(look.current);
  });

  return null;
}
