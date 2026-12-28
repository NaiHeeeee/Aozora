// SPDX-License-Identifier: MPL-2.0
// All shapes are original outlines on a 24 unit grid.
const outlines = {
  preview: 'M4 4h16q2 0 2 2v12q0 2-2 2H4q-2 0-2-2V6q0-2 2-2ZM10 9l5 3-5 3Z',
  guide: 'M12 6C9 4 6 3 2 4v14c4-1 7 0 10 2 3-2 6-3 10-2V4c-4-1-7 0-10 2Zm0 0v14',
  download: 'M12 2v13m-5-5 5 5 5-5M3 14v5q0 2 2 2h14q2 0 2-2v-5',
  cloud: 'M6 18h12a4.5 4.5 0 1 0-.6-9A6.4 6.4 0 0 0 5 10a4 4 0 0 0 1 8Z',
  drive: 'M9 3h6l7 12-3.5 6h-13L2 15 9 3Zm0 0 7 12h6M5.5 21l7-12m-3.5 6H16',
  globe: 'M2 12a10 10 0 1 0 20 0 10 10 0 1 0-20 0ZM12 2a4.7 10 0 1 0 0 20 4.7 10 0 1 0 0-20ZM2 12h20',
  menu: 'M3 5h18M3 12h18M3 19h18',
  close: 'M5 5l14 14M19 5 5 19',
  down: 'M6 9l6 6 6-6', back: 'm15 5-7 7 7 7', next: 'M4 12h16m-6-6 6 6-6 6',
  expand: 'M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6',
  changelog: 'M5 4h13q2 0 2 2v13q0 2-2 2H5q-2 0-2-2V6q0-2 2-2Zm2-2v5m8-5v5M7 12h9M7 16h6',
  faq: 'M21.5 11c0 5-4.2 9-9.5 9a10 10 0 0 1-4-.8L3 21l1.4-4.6a8.6 8.6 0 0 1-2-5.4c0-5 4.3-9 9.6-9s9.5 4 9.5 9ZM9 8.5c0-3.3 6-3.5 6 0 0 2-3 2.3-3 4.1m0 3h.01',
  options: 'M3 6h6m4 0h8M3 12h12m4 0h2M3 18h2m4 0h12M9 6a2 2 0 1 0 4 0 2 2 0 1 0-4 0Zm6 6a2 2 0 1 0 4 0 2 2 0 1 0-4 0ZM5 18a2 2 0 1 0 4 0 2 2 0 1 0-4 0Z',
  music: 'M9 17V6l12-3v11M9 10l12-3M9 17a3.5 2.8-20 1 1-7 1 3.5 2.8-20 1 1 7-1Zm12-3a3.5 2.8-20 1 1-7 1 3.5 2.8-20 1 1 7-1Z',
  camera: 'M4 7h4l2-3h5l2 3h3q2 0 2 2v9q0 2-2 2H4q-2 0-2-2V9q0-2 2-2Zm4 6a4 4 0 1 0 8 0 4 4 0 1 0-8 0Z',
  wallpaper: 'M4 3h16q2 0 2 2v11q0 2-2 2H4q-2 0-2-2V5q0-2 2-2ZM2 14l5-5 4 4 4-4 7 7M12 18v3m-5 0h10',
  code: 'm7 6-6 6 6 6m10-12 6 6-6 6M14 3l-4 18',
  check: 'm12 2 9 4v5q0 7-9 11-9-4-9-11V6Zm-4 9 3 3 5-5',
  link: 'm9 14 6-5m-4-2 3-3c5-5 11 2 6 7l-3 3m-4 3-3 3c-5 5-11-2-6-7l3-3',
  up: 'm5 11 7-7 7 7M12 4v16', plus: 'M4 12h16m-8-8v16',
  external:'M9 4H4v16h16v-5M12 12l9-9m-7 0h7v7'
}

export function icon(name) {
  const path = name === 'windows'
    ? '<path fill="currentColor" stroke="none" d="M2 2h9v9H2Zm11 0h9v9h-9ZM2 13h9v9H2Zm11 0h9v9h-9Z"/>'
    : `<path d="${outlines[name]}"/>`
  return `<svg class="icon" width="20" height="20" viewBox="0 0 24 24" stroke="currentColor" fill="none" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.8" aria-hidden="true">${path}</svg>`
}
