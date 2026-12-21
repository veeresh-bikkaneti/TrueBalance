import { useSyncExternalStore } from 'react';
import { point } from './point';
import { walk } from './walk';

export const useWalk = () => useSyncExternalStore(walk.subscribe, walk.snapshot, walk.snapshot);
export const usePoint = () => useSyncExternalStore(point.subscribe, point.snapshot, point.snapshot);
