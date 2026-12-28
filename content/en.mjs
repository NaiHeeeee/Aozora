// SPDX-License-Identifier: MPL-2.0
export default {
  brand: 'Aozora',
  nav: { home: 'Home', preview: 'Preview', download: 'Downloads', changelog: 'Updates', guide: 'Guide', faq: 'FAQ', license: 'Licenses and source', privacy: 'Privacy and resources' },
  menu: 'Navigation', language: 'Switch language', skip: 'Skip to content', close: 'Close', contents: 'On this page',
  title: 'Interactive wallpaper for Windows',
  description: 'Preview a local scene, frame the picture and choose a soundtrack. Aozora brings interactive wallpaper to your Windows desktop.',
  headline: ['Your scenes,', 'on your desktop.'],
  windows: 'Get for Windows', needs: 'Library required', resources: 'Get resources', start: 'User guide',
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
    note: 'Choose this package if you already have a library. It includes the player and Spine. Scenes and music are available separately.',
    before: 'You can prepare the library now.',
    library: 'Resource pack', librarySums: 'Library checksums', openLibrary: 'Open a library',
    libraryInfo: 'The public library is available on GitHub without signing in. For a full installation, download both ZIP files, Part 1 and Part 2. You can skip the individual packs. If you already have a library, open it directly.',
    bundle: 'Windows player files', source: 'Matching source', sums: 'SHA-256 checksums',
    sourceNote: 'The source for this build, including its adapter and dependency versions.',
    sumsNote: 'Verify the player and source archives against this list.',
    verify: 'Verify the player and source', check: 'Open PowerShell in your download folder. Calculate the SHA-256 hash of each ZIP and compare it with the list for this version. If either differs, stop before extracting or running any files.',
    integrity: 'A match confirms the files agree with the list. Always check where the files came from.',
    baidu: 'Baidu Netdisk', unavailable: 'Unavailable',
    full: 'All-in-one package', openFull: 'Start the all-in-one package',
    fullInfo: 'For a first installation, one archive contains the Windows player and the complete library. You can skip both resource ZIPs below.'
  },
  license: {
    intro: 'Find the source for your version, review redistribution requirements and check which terms cover third-party software and game content.',
    pending: 'This is the project address. Downloads for the Windows player and matching source are pending.',
    sections: {
      project: ['Main repository', 'Aozora is an independent, unofficial interactive wallpaper tool for Windows. The main repository maintains the application, launcher, original tools and documentation. This site lives on its gh-pages branch.'],
      covered: ['MPL-2.0 coverage', 'MPL-2.0 covers the original code of the application, launcher, project tools and website. When distributing covered source files or modifications to them, retain the applicable notices and keep those files under MPL-2.0.', 'If you distribute executables, make the corresponding covered source and changes available to recipients promptly by reasonable means. Tell them how to obtain it. Independent files can have their own terms.'],
      companion: ['Matching source', 'Once a release is available, get Aozora-source.zip and SHA256SUMS.txt for the same Windows player from Downloads. Check the version and hashes first. The current branch may differ from the released version.', 'The all-in-one package keeps the matching source in its Aozora folder. Read LICENSE and THIRD-PARTY-LICENSES.txt at the root of each archive. Retain the relevant files, licenses and copyright notices when redistributing.'],
      tooling: ['Resource tools', 'The resource repository maintains catalogs, release notes, checksums and packaging tools. Its tools use GPL-3.0-or-later separately. This applies to the covered code and grants no right to redistribute game assets.'],
      spine: ['Developing with Spine', 'The proprietary Spine Runtimes License Agreement covers spine-unity, spine-csharp, spine-timeline and derivative material subject to that agreement. Runtime files are maintained separately from the original code.', 'To integrate, modify or develop a version that includes Spine, obtain a valid Spine Editor license of your own and check the integration and distribution terms. The original runtime notice is in Resources/Notices/Spine-LICENSE.txt in the player and Modules/SpineUnity/Spine-LICENSE.txt in its matching source.'],
      engine: ['Unity and dependencies', 'Unity Runtime, Mono and other packages retain their respective terms. See Resources/Notices and THIRD-PARTY-LICENSES.txt in the player for component versions, license texts and credits. Check each component before repackaging.'],
      rights: ['Game content and liability', 'Aozora has no affiliation with the Blue Archive publishers or developers. Game names, trademarks, characters, models, artwork, music and voices belong to their respective owners. Public access, code licenses and file verification do not grant rights to redistribute game content.', 'Use and share content only as permitted. Software covered by MPL-2.0 is provided as is. Sections 6 and 7 cover warranty and liability, subject to any mandatory protections under applicable law.']
    }
  },
  privacy: {
    intro: 'What this site, the Windows app and download providers handle, and how to control network access and files on your device.',
    github: 'GitHub Privacy Statement', unity: 'Unity Privacy Policy',
    sections: {
      site: ['Using the website', 'This site has no sign-in, ads or analytics scripts. Language selection changes the URL. Selecting Copy in the FAQ asks your browser to write only the link to that answer to your clipboard.', 'Local previews run on your own computer. When the site is served by GitHub Pages, GitHub records IP addresses for security.'],
      device: ['On this device', 'The app saves an installation ID, language, preferences, library location, favorites and playback history. The ID distinguishes local installations. Opening a library reads the selected folder. The app can also read local cursors, sound effects and intro media you choose.', 'On Windows, runtime data is usually in %USERPROFILE%/AppData/LocalLow/Aozora Desktop/晴窗 Aozora. Logs may contain system details, errors, file paths and resource identifiers.'],
      online: ['Resource checks', 'Networking is off on a fresh installation. Starting the app, going online and opening the resource panel do not trigger a check. A manual check requests latest.json from GitHub over HTTPS and fetches resources.json if needed. The verified catalog stays in memory for the current process.', 'Resource checks do not upload local files, directory listings, accounts or installation IDs. No GitHub token is needed. After you confirm, requests for .ldpack files identify a version and digest. GitHub and your proxy may see your IP address, request time, target and resume range. Requested packs may reveal your selection.'],
      scope: ['Writing to your library', 'Confirmed imports and updates write to the destination library. Without a current library, the default import location is AozoraLibrary in the application data folder. A canceled or interrupted transfer may leave partial downloads in .updates for resuming.', 'Local libraries and offline packs work without a network connection. Make sure you have permission to use assets and check redistribution rights before sharing them.'],
      downloads: ['Download providers', 'Selecting an available GitHub Releases, Baidu Netdisk or Google Drive link takes you to that provider. The provider may handle visits, sign-in and download requests under its own policies. This site does not collect your account, password or access code.', 'App version checks are separate. With an app update address configured, the app contacts that server only when you test the connection or request a version check.'],
      service: ['System and Unity', 'The network switch covers the corresponding features in Aozora. Your operating system, browser and Unity engine have separate settings. Engine components may process device, product and diagnostic data depending on the version and services in use.'],
      control: ['Managing your data', 'You can turn off networking or change the proxy in Settings. Removing the portable app can leave preferences, logs and independent libraries on the device. Exit the app and back up important data, including favorites and custom content, before cleanup.', 'Remove installation IDs, usernames, personal paths, credentials and private addresses before reporting issues. Share only relevant log excerpts. To correct or remove data, check local settings or contact the software provider.']
    }
  },
  changes: {
    next: 'Upcoming', published: 'Released', notes: 'Release notes', upgrade: 'Before upgrading',
    intro: 'Playback and library features planned for the next Windows release.', live: 'Features and upgrade notes for the current Windows player.',
    items: [
      ['Scenes and sound', 'Play character animations and stories with voice, subtitles and music. Replay restarts the scene and soundtrack together. Preview a new track while paused.'],
      ['A separate library', 'Choose lobbies, stories, music and shared atlases individually or get the complete library from the public repository.'],
      ['Manual updates', 'Check for app and resource updates separately. Review dependencies, conflicts and download size before you install.']
    ],
    warning: 'Back up your library and extract the new version to a fresh folder. If your test library uses a higher revision, keep it intact and install to a different location.'
  },
  guide: {
    intro: 'Open a library you already have, download the full collection, choose individual items online or import an offline pack.',
    sections: {
      install: ['Extract and launch', 'Verify the checksums and extract the full Windows ZIP to a new folder. Keep Aozora.exe and the Resources folder side by side. Run Aozora.exe. If the app only supports library management, switch to the Windows player.'],
      full: ['Start the all-in-one package', 'Verify the archive using the .zip.sha256 file next to it. Extract everything to a new folder. Run 启动晴窗.cmd inside Aozora to open the bundled library. Starting Aozora.exe directly may reopen your previous library.'],
      library: ['Open library', 'Select “Open library” and choose the folder containing library.json. For a new installation, verify both ZIP files against the checksums for that release. Extract them in order to the same new folder, then open AozoraLibrary.'],
      offline: ['Import offline pack', 'Place resources.json and the required .ldpack files together. Back up your library, select “Import offline pack” and choose resources.json. Review the destination and selected items, then select “Install now”.'],
      prepare: ['Starting without a library', 'Aozora cannot play a game installation, loose images or an empty folder. Get the full library from Downloads or use a player that supports the full catalog to choose individual scenes online.'],
      options: ['Scene options', 'Pick a scene in Library. At the bottom left, Scene options lets you adjust the picture, interactions and default scene. Animation, voice and subtitles depend on the files in your library.'],
      music: ['Music', 'New installs start muted. Press M for sound. Open Music to preview tracks. A preview keeps the original song paused. Save to use the new track when playback resumes. Mute and occlusion rules still apply.'],
      camera: ['Camera', 'Open Camera or press Ctrl + E. Drag with the left button to move the picture. Drag vertically with the right button to zoom. Scroll to rotate. Hold Shift for fine adjustments.'],
      wallpaper: ['Wallpaper', 'Select Wallpaper at the top left. Right-click Aozora in the system tray to control playback, return to the window or quit. Launch at startup is a separate setting.'],
      shortcuts: ['Keyboard shortcuts', 'Close text fields and dialogs before using these shortcuts in the player.'],
      updates: ['Get resources online', 'Network access is off by default. Select “Get resources”, then “Go online” and “Check for updates”. If you already use a library, open the update panel from the resource manager. The public repository requires no GitHub account or token.'],
      safety: ['Backups and privacy', 'Back up the target library before installing or updating. Imports write to that folder. Remove personal paths, installation identifiers and credentials before sharing logs.']
    },
    keys: ['Show or hide controls', 'Previous or next scene', 'Toggle mute', 'Enter or exit camera controls', 'Flip horizontally', 'Reset framing'],
    updateSteps: 'Choose scenes, music or shared atlases and select “Review selection”. Aozora includes required dependencies, shows the download size and skips items that conflict with local edits. Select “Install now” when ready. Going online alone does not start a download.'
  },
  faq: {
    intro: 'Find a fix or copy a link to a specific answer.',
    share: 'Copy link to answer', copied: 'Link copied', manual: 'Copy the link below', more: 'See related steps',
    items: {
      folder: ['Why can’t I open my game folder?', 'Select the library folder containing library.json. If you downloaded two ZIP files, extract both to the same new folder and open AozoraLibrary.'],
      packs: ['Why does the importer say a pack is missing?', 'Keep resources.json and the required .ldpack files in the same folder. If you have the two installation ZIP files, extract them and open the library directly. You can skip the importer.'],
      silent: ['Why is the scene silent?', 'Press M in the player to unmute it. Check system volume, app volume and the settings for covered windows. Some scenes have no voice or music.'],
      network: ['What if a resource check fails?', 'Make sure network access is on. Check that your connection or proxy can reach GitHub, then select “Check for updates” again. The public repository needs no token. You can also get both ZIP files on another device or import an offline pack.'],
      playback: ['Why can I manage the library but not play scenes?', 'Use the Windows player with Spine included. Extract the entire archive. There is no need to copy runtime files manually.'],
      exit: ['How do I return from wallpaper mode?', 'Right-click Aozora in the system tray and return to the window. Quit from the same menu to stop the player.']
    }
  },
  disclaimer: 'Aozora is an unofficial tool with no affiliation to Blue Archive. Game names, characters and assets belong to their respective rights holders.',
  top: 'Back to top'
}
