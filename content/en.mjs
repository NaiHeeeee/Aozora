// SPDX-License-Identifier: MPL-2.0
export default {
  brand: 'Aozora',
  nav: { home: 'Home', preview: 'Preview', download: 'Downloads', changelog: 'Updates', guide: 'Guide', faq: 'FAQ' },
  menu: 'Navigation', language: 'Switch language', skip: 'Skip to content', close: 'Close', contents: 'On this page',
  title: 'Interactive wallpaper for Windows',
  description: 'Preview a local scene, frame the picture and choose a soundtrack. Aozora brings interactive wallpaper to your Windows desktop.',
  headline: ['Your scenes,', 'on your desktop.'],
  windows: 'Get for Windows', needs: 'Requires a local library', start: 'User guide',
  character: 'Azusa (Swimsuit)',
  image: 'Azusa (Swimsuit) by the sea at sunset. Her name and the Wallpaper button are at the top left. Scene options, Music and Camera are at the bottom left, and Library is at the bottom right.',
  caption: 'Memorial Lobby · Test build · Simplified Chinese UI',
  enlarge: 'Enlarge', fit: 'Fit to window', actual: 'Actual size', zoomHelp: 'At actual size, drag or use the arrow keys to pan.',
  learn: 'See the steps',
  features: [
    ['Scene options', 'Adjust the picture and interactions at the bottom left. If you like this stretch of coastline, set Azusa (Swimsuit) as your default scene.'],
    ['Music', 'Preview a track from your library. If you pause first, the scene and the original song stay paused. Cancel to keep your place.'],
    ['Camera', 'Move, zoom or rotate the view to frame Azusa and the shoreline on your desktop.'],
    ['Wallpaper', 'Select the yellow button at the top left of the player. You can return to the window from the system tray.']
  ],
  download: {
    player: 'Windows player', pending: 'Not yet available', ready: 'Available',
    note: 'The player includes Spine. Bring your own game assets. No separate runtime installation is needed.',
    before: 'While the release is being prepared, check which library formats work and how to install the player.',
    bundle: 'Companion files', source: 'Matching source', sums: 'SHA-256 checksums',
    sourceNote: 'The source for this build, including its adapter and dependency versions.',
    sumsNote: 'Verify the player and source archives against this list.',
    verify: 'Verify your download', check: 'Open PowerShell in your download folder. Calculate the SHA-256 hash of each ZIP and compare it with the list for this version. If either differs, stop before extracting or running any files.',
    integrity: 'A match confirms the files agree with the list. Always check where the files came from.',
    license: 'Licenses and source', terms: 'The Aozora application, launcher and original tools use MPL-2.0. When distributing a binary, make the corresponding covered source files and your changes available to recipients and explain how to get them.',
    others: 'Unity and its components retain their own terms. The proprietary Spine license covers spine-unity and Spine Runtimes. You need a valid Spine Editor license to integrate Spine or develop a version that includes it.',
    notices: 'See LICENSE and THIRD-PARTY-LICENSES.txt in each archive. The software license grants no rights to use or distribute game assets.',
    repository: 'Source repository', planned: 'Planned repository', from: 'Use the source archive attached to the matching release.',
    privacy: 'Privacy and resources', privacyText: 'The player stores your language, settings, library location and playback history on this device. Networking is off on a fresh install. You can use a local library or offline pack that you have permission to access. This site does not need account credentials or access to your folders.'
  },
  changes: {
    next: 'Upcoming', published: 'Released', notes: 'Release notes', upgrade: 'Before upgrading',
    intro: 'These changes are planned for the upcoming release. The release notes will be available when downloads open.', live: 'Changes and upgrade notes for the current Windows player.',
    items: [
      ['Scenes and sound', 'Play character animations and stories with voice, subtitles and music. Replay restarts the scene and soundtrack together. Preview a new track while paused.'],
      ['Library updates', 'The catalog covers lobbies, stories, separate music tracks and shared atlases. Start with a matching two-part archive or an offline pack.'],
      ['You choose when to update', 'App and library updates are separate. Check manually, review dependencies, conflicts and download size, then choose whether to install. The resource repository is currently private.']
    ],
    warning: 'Back up your library and extract the new version to a fresh folder. If your test library uses a higher revision, keep it intact and install to a different location.'
  },
  guide: {
    intro: 'Start with the files you have, then choose a scene and set it as your wallpaper.',
    sections: {
      install: ['Extract and launch', 'Verify the checksums and extract the full Windows ZIP to a new folder. Keep Aozora.exe and the Resources folder side by side. Run Aozora.exe. If the app only supports library management, switch to the Windows player.'],
      library: ['Open library', 'Choose “Open library” and select the folder containing library.json. For a matching two-part starter archive, verify both checksums and extract both parts in order into one new folder. Open the resulting AozoraLibrary folder.'],
      offline: ['Import offline pack', 'Keep resources.json and the matching .ldpack files together. Choose “Import offline pack” and select the manifest. Check the target folder, back up existing files and confirm the installation after validation.'],
      prepare: ['No compatible library yet?', 'The app and its source include no game assets. A game installation, loose images or an empty folder will not work. Supply an Aozora library or an offline pack you have permission to use.'],
      options: ['Scene options', 'Pick a scene in Library. At the bottom left, Scene options lets you adjust the picture, interactions and default scene. Animation, voice and subtitles depend on the files in your library.'],
      music: ['Music', 'New installs start muted. Press M for sound. Open Music to preview tracks. A preview keeps the original song paused. Save to use the new track when playback resumes. Mute and occlusion rules still apply.'],
      camera: ['Camera', 'Open Camera or press Ctrl + E. Drag with the left button to move the picture. Drag vertically with the right button to zoom. Scroll to rotate. Hold Shift for fine adjustments.'],
      wallpaper: ['Wallpaper', 'Select Wallpaper at the top left. Right-click Aozora in the system tray to control playback, return to the window or quit. Launch at startup is a separate setting.'],
      shortcuts: ['Keyboard shortcuts', 'Close text fields and dialogs before using these shortcuts in the player.'],
      updates: ['Updates and offline use', 'Networking is off on a fresh install. After enabling it, select “Check for updates” to start a check. The private resource repository may reject anonymous requests. Use your local library or offline pack. Do not enter a GitHub token.'],
      safety: ['Backups and privacy', 'Back up the target library before installing or updating. Imports write to that folder. Remove personal paths, installation identifiers and credentials before sharing logs.']
    },
    keys: ['Show or hide controls', 'Previous or next scene', 'Toggle mute', 'Enter or exit camera controls', 'Flip horizontally', 'Reset framing'],
    updateSteps: 'If the catalog is available, choose content and select “Review selection”. Check dependencies, size and conflicts before installing. Conflicting local edits are skipped. The remaining changes take effect together after verification.'
  },
  faq: {
    intro: 'Find a fix or copy a link to a specific answer.',
    share: 'Copy link to answer', copied: 'Link copied', manual: 'Copy the link below', more: 'See related steps',
    items: {
      folder: ['Why can’t I open my game folder?', 'Look for a folder containing library.json. Aozora reads a compatible library. A game installation or a folder of images alone will not work.'],
      packs: ['Why does the importer say a pack is missing?', 'Keep resources.json and all required .ldpack files for the same release in one folder. Incremental updates can also require packs from earlier releases.'],
      silent: ['Why is the scene silent?', 'Press M in the player to unmute it. Check system volume, app volume and the settings for covered windows. Some scenes have no voice or music.'],
      network: ['Why can’t I get resources online?', 'The repository is private, so anonymous requests may return 404. Open a local library or import an offline pack. Do not paste an access token into the app.'],
      playback: ['Why can I manage the library but not play scenes?', 'Use the Windows player with Spine included. Extract the entire archive. There is no need to copy runtime files manually.'],
      exit: ['How do I return from wallpaper mode?', 'Right-click Aozora in the system tray and return to the window. Quit from the same menu to stop the player.']
    }
  },
  disclaimer: 'Aozora is an unofficial tool with no affiliation to Blue Archive. Game names, characters and assets belong to their respective rights holders.',
  top: 'Back to top'
}
