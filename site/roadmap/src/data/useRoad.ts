import { useEffect, useState } from 'react';
import mission from '../content/mission.json';
import { parseBoard, parseReleases, type Board, type Release } from './parseBacklog';
import { buildStops, type Mission, type Stop } from './stops';

export type Road = { stops: Stop[]; board: Board; releases: Release[]; mission: Mission };

// Relative to the page, so the dev server and the published page read the same files.
const BOARD = '../backlog/backlog.md';
const CHANGELOG = '../CHANGELOG.md';

const text = async (url: string) => {
  const response = await fetch(url, { cache: 'no-store' });
  if (!response.ok) throw new Error(`${url} answered ${response.status}`);
  return response.text();
};

export function useRoad(): { road: Road | null; error: string | null } {
  const [road, setRoad] = useState<Road | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let live = true;
    (async () => {
      try {
        const [boardText, changelog] = await Promise.all([text(BOARD), text(CHANGELOG).catch(() => '')]);
        if (!live) return;
        const board = parseBoard(boardText);
        if (!board.rows.length) throw new Error('the board file has no rows');
        const releases = parseReleases(changelog);
        setRoad({
          board,
          releases,
          mission: mission as Mission,
          stops: buildStops(board, mission as Mission, releases),
        });
      } catch (cause) {
        if (live) setError(cause instanceof Error ? cause.message : 'the board did not load');
      }
    })();
    return () => {
      live = false;
    };
  }, []);

  return { road, error };
}
