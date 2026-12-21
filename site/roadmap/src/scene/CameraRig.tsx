import { useFrame, useThree } from '@react-three/fiber';
import { useRef } from 'react';
import * as THREE from 'three';
import { walk } from '../state/walk';
import { cameraPose } from './camera';

const damp = THREE.MathUtils.damp;

/** Behind the walker on the road, easing in to read the board it stops at. */
export function CameraRig({ count }: { count: number }) {
  const { camera } = useThree();
  const read = useRef(0);
  const look = useRef(new THREE.Vector3(0, 1.2, 0));
  const position = useRef(new THREE.Vector3());
  const target = useRef(new THREE.Vector3());

  useFrame((_, delta) => {
    const step = Math.min(delta, 0.1);
    read.current += (walk.reading - read.current) * (1 - Math.exp(-3.4 * step));
    const pose = cameraPose(walk.progress, walk.index, count, read.current);
    position.current.copy(pose.position);
    target.current.copy(pose.target);

    camera.position.set(
      damp(camera.position.x, position.current.x, 3.6, step),
      damp(camera.position.y, position.current.y, 3.6, step),
      damp(camera.position.z, position.current.z, 3.6, step),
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
