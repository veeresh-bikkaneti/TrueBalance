import { Canvas } from '@react-three/fiber';
import * as THREE from 'three';
import { Fragment, useEffect, useState } from 'react';
import type { Stop } from '../data/stops';
import { walk } from '../state/walk';
import { FOV } from './camera';
import { CameraRig } from './CameraRig';
import { Confetti } from './Confetti';
import { FinishArch } from './FinishArch';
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
        const isDestination = stop.kind === 'destination';
        const eyebrow = stop.kind === 'milestone' && stop.date ? `Released ${stop.date}` : stop.eyebrow;
        return (
          <Fragment key={stop.id}>
            {isDestination ? (
              <>
                <FinishArch place={place} count={stops.length} />
                <Confetti place={place} count={stops.length} />
              </>
            ) : (
              <Signpost
                place={place}
                yaw={yaw}
                eyebrow={eyebrow}
                title={stop.title}
                tall={stop.kind === 'mission' || stop.kind === 'vision'}
              />
            )}
          </Fragment>
        );
      })}
      <Mascot count={stops.length} />
      <CameraRig count={stops.length} />
    </Canvas>
  );
}
