import { useMemo } from 'react';
import * as THREE from 'three';
import type { Stop } from '../data/stops';
import { point } from '../state/point';
import { boardTexture, plateTexture } from './paint';

type Props = { place: THREE.Vector3; yaw: number; stop: Stop };

const COLUMNS = 4;
const MAX_ROWS = 3;
const PLATE = { width: 0.78, height: 0.3, gapX: 0.09, gapY: 0.1 };

/** A milestone board: chunk name, its count, and one plate per ticket shown. */
export function MilestoneBoard({ place, yaw, stop }: Props) {
  const count = stop.total ? `${stop.done} / ${stop.total}` : '—';
  const texture = useMemo(
    () => boardTexture(stop.eyebrow, stop.title, count, stop.total ? stop.done / stop.total : 0),
    [stop.eyebrow, stop.title, count, stop.done, stop.total],
  );

  const shown = stop.plates.slice(0, COLUMNS * MAX_ROWS);
  const gridWidth = Math.min(shown.length, COLUMNS) * (PLATE.width + PLATE.gapX) - PLATE.gapX;
  const poleHeight = place.y + 2.5;
  // The sign panel bottoms out at place.y + 1.09; start the plates just below it so none of a plate
  // hides under the sign, and stack the rest downward.
  const firstRow = place.y + 0.88;

  return (
    <group position={[place.x, 0, place.z]} rotation={[0, yaw, 0]}>
      <mesh position={[0, poleHeight / 2, -0.18]} castShadow>
        <boxGeometry args={[0.12, poleHeight, 0.12]} />
        <meshStandardMaterial color="#8a8578" roughness={0.9} />
      </mesh>
      <mesh position={[0.18, place.y + 1.95, 0]} castShadow>
        <boxGeometry args={[3.8, 1.72, 0.06]} />
        <meshStandardMaterial color="#0f1b2b" roughness={0.8} />
      </mesh>
      <mesh position={[0.18, place.y + 1.95, 0.04]}>
        <planeGeometry args={[3.74, 1.66]} />
        <meshBasicMaterial map={texture} toneMapped={false} />
      </mesh>
      {shown.map((plate, i) => {
        const col = i % COLUMNS;
        const row = Math.floor(i / COLUMNS);
        return (
          <mesh
            key={plate.id}
            position={[
              -gridWidth / 2 + PLATE.width / 2 + col * (PLATE.width + PLATE.gapX),
              firstRow - row * (PLATE.height + PLATE.gapY),
              0.05,
            ]}
            onPointerOver={(event) => {
              event.stopPropagation();
              point.set({ id: plate.id, done: plate.done, gap: plate.gap }, event.nativeEvent.clientX, event.nativeEvent.clientY);
            }}
            onPointerOut={() => point.clear()}
          >
            <planeGeometry args={[PLATE.width, PLATE.height]} />
            <meshBasicMaterial map={plateTexture(plate.id, plate.done)} toneMapped={false} />
          </mesh>
        );
      })}
      {shown.length === 0 && (
        <mesh position={[0.18, place.y + 0.72, 0.04]}>
          <planeGeometry args={[1.9, 0.3]} />
          <meshStandardMaterial color="#c9d1dd" roughness={0.95} />
        </mesh>
      )}
      <mesh position={[0, place.y + 2.75, 0]} castShadow>
        <sphereGeometry args={[0.07, 10, 10]} />
        <meshStandardMaterial color="#1f6b4f" roughness={0.7} />
      </mesh>
    </group>
  );
}
