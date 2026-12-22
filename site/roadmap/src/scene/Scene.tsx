import { Canvas, useFrame } from '@react-three/fiber';
import * as THREE from 'three';
import { Fragment, useEffect, useRef, useState } from 'react';
import type { Stop } from '../data/stops';
import { walk } from '../state/walk';
import { FOV } from './camera';
import { CameraRig } from './CameraRig';
import { Mascot } from './Mascot';
import { Road } from './Road';
import { Signpost } from './Signpost';
import { boardAt, stopPositions } from './curve';
import { skyTexture } from './paint';

function useVisible() {
  const [visible, setVisible] = useState(() => typeof document === 'undefined' || document.visibilityState !== 'hidden');
  useEffect(() => {
    const onVisibility = () => setVisible(document.visibilityState !== 'hidden');
    document.addEventListener('visibilitychange', onVisibility);
    return () => document.removeEventListener('visibilitychange', onVisibility);
  }, []);
  return visible;
}

/** A soft gradient shell, so the road runs into depth instead of stopping at a hard edge. */
function Sky() {
  const texture = useState(() => skyTexture())[0];
  return (
    <mesh scale={[130, 130, 130]}>
      <sphereGeometry args={[1, 24, 16]} />
      <meshBasicMaterial map={texture} side={THREE.BackSide} fog={false} depthWrite={false} toneMapped={false} />
    </mesh>
  );
}

/**
 * The light at the end of the road: a warm lamp over the destination gate that rises once the
 * walker arrives and settles, so the reveal happens when the reader is there to see it.
 */
function DestinationLamp({ place, count }: { place: THREE.Vector3; count: number }) {
  const lamp = useRef<THREE.PointLight>(null);
  const orb = useRef<THREE.Mesh>(null);
  useFrame((_, dt) => {
    const arrived = walk.settled && walk.index === count - 1;
    const goal = arrived ? 1 : 0.12;
    const eased = 1 - Math.exp(-2.6 * Math.min(dt, 0.1));
    if (lamp.current) lamp.current.intensity += (goal * 90 - lamp.current.intensity) * eased;
    if (orb.current) {
      const material = orb.current.material as THREE.MeshStandardMaterial;
      material.emissiveIntensity += (goal * 1.6 - material.emissiveIntensity) * eased;
    }
  });
  return (
    <group position={[place.x, place.y, place.z]}>
      <pointLight ref={lamp} position={[0, 3.4, 0.6]} intensity={10} distance={26} decay={2} color="#ffd9a0" />
      <mesh ref={orb} position={[0, 3.4, 0.6]} castShadow>
        <sphereGeometry args={[0.14, 12, 12]} />
        <meshStandardMaterial color="#f7e8c8" emissive="#ffcf8a" emissiveIntensity={0.2} roughness={0.4} />
      </mesh>
    </group>
  );
}

export default function Scene({ stops }: { stops: Stop[] }) {
  const visible = useVisible();

  useEffect(() => {
    walk.setStops(stopPositions(stops.length));
  }, [stops.length]);

  return (
    <Canvas
      shadows="soft"
      frameloop={visible ? 'always' : 'never'}
      dpr={[1, 1.75]}
      gl={{ antialias: true, alpha: true, powerPreference: 'high-performance' }}
      camera={{ fov: FOV, position: [3.4, 6.2, 22], near: 0.1, far: 220 }}
      aria-hidden="true"
    >
      <fog attach="fog" args={['#e8eee6', 26, 78]} />
      <Sky />
      <hemisphereLight args={['#ffffff', '#c9c2ad', 0.9]} />
      <directionalLight
        position={[9, 15, 11]}
        intensity={1.25}
        castShadow
        shadow-mapSize={[1024, 1024]}
        shadow-bias={-0.0008}
        shadow-camera-left={-26}
        shadow-camera-right={26}
        shadow-camera-top={26}
        shadow-camera-bottom={-26}
        shadow-camera-near={1}
        shadow-camera-far={70}
      />
      <directionalLight position={[-9, 7, -14]} intensity={0.32} />
      <Road />
      {stops.map((stop, i) => {
        const { place, yaw } = boardAt(i, stops.length);
        const eyebrow = stop.kind === 'milestone' && stop.date ? `Released ${stop.date}` : stop.eyebrow;
        return (
          <Fragment key={stop.id}>
            <Signpost
              place={place}
              yaw={yaw}
              eyebrow={eyebrow}
              title={stop.title}
              tall={stop.kind === 'mission' || stop.kind === 'vision' || stop.kind === 'destination'}
            />
            {stop.kind === 'destination' && <DestinationLamp place={place} count={stops.length} />}
          </Fragment>
        );
      })}
      <Mascot count={stops.length} />
      <CameraRig count={stops.length} />
    </Canvas>
  );
}
