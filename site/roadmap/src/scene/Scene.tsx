import { Canvas } from '@react-three/fiber';
import { useEffect, useState } from 'react';
import type { Stop } from '../data/stops';
import { walk } from '../state/walk';
import { CameraRig } from './CameraRig';
import { Mascot } from './Mascot';
import { MilestoneBoard } from './MilestoneBoard';
import { Road } from './Road';
import { Signpost } from './Signpost';
import { boardAt, stopPositions } from './curve';

function useVisible() {
  const [visible, setVisible] = useState(() => typeof document === 'undefined' || document.visibilityState !== 'hidden');
  useEffect(() => {
    const onVisibility = () => setVisible(document.visibilityState !== 'hidden');
    document.addEventListener('visibilitychange', onVisibility);
    return () => document.removeEventListener('visibilitychange', onVisibility);
  }, []);
  return visible;
}

export default function Scene({ stops }: { stops: Stop[] }) {
  const visible = useVisible();

  useEffect(() => {
    walk.setStops(stopPositions(stops.length));
  }, [stops.length]);

  return (
    <Canvas
      frameloop={visible ? 'always' : 'never'}
      dpr={[1, 1.75]}
      gl={{ antialias: true, alpha: true, powerPreference: 'high-performance' }}
      camera={{ fov: 42, position: [3.4, 6.2, 22], near: 0.1, far: 220 }}
      aria-hidden="true"
    >
      <fog attach="fog" args={['#e8eee6', 24, 72]} />
      <hemisphereLight args={['#ffffff', '#c9c2ad', 0.9]} />
      <directionalLight position={[7, 13, 9]} intensity={1.2} />
      <directionalLight position={[-9, 7, -14]} intensity={0.32} />
      <Road />
      {stops.map((stop, i) => {
        const { place, yaw } = boardAt(i, stops.length);
        return stop.kind === 'milestone' ? (
          <MilestoneBoard key={stop.id} place={place} yaw={yaw} stop={stop} />
        ) : (
          <Signpost
            key={stop.id}
            place={place}
            yaw={yaw}
            eyebrow={stop.eyebrow}
            title={stop.title}
            tall={stop.kind === 'mission' || stop.kind === 'vision'}
          />
        );
      })}
      <Mascot count={stops.length} />
      <CameraRig count={stops.length} />
    </Canvas>
  );
}
