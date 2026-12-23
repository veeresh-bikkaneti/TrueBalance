import type { Publication } from '../data/loadSite';
import { RELEASES_PAGE } from '../data/loadSite';
import { siteUrl } from '../shell/site';
import content from '../content/home.json';

const copy = content.download;

/**
 * The one download action, used twice on Home. It answers from the publication state only.
 * While the data loads (`undefined`) it shows the screens button alone and keeps the second
 * slot's space, so nothing moves when the answer arrives.
 */
export function DownloadAction({ publication }: { publication: Publication | undefined }) {
  const screens = siteUrl('screens/');
  if (!publication) {
    return (
      <>
        <a className="btn" href={screens}>
          {copy.screens}
        </a>
        <span className="reserve" aria-hidden="true" />
      </>
    );
  }
  if (publication.state === 'published') {
    return (
      <>
        <a className="btn" href={publication.url}>
          {copy.primary}
        </a>
        <a className="more" href={screens}>
          {copy.screens}
        </a>
      </>
    );
  }
  if (publication.state === 'none') {
    return (
      <>
        <a className="btn" href={screens}>
          {copy.screens}
        </a>
        <span className="soon">{copy.opensSoon}</span>
      </>
    );
  }
  return (
    <>
      <a className="btn" href={screens}>
        {copy.screens}
      </a>
      <a className="more" href={RELEASES_PAGE}>
        {copy.releasesPage}
      </a>
    </>
  );
}
