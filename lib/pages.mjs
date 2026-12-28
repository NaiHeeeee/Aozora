// SPDX-License-Identifier: MPL-2.0
import { icon } from './icons.mjs'
import { languages, routes, route, topics } from './routes.mjs'
import { repo } from './release.mjs'

const keys = ['Tab', '← / →', 'M', 'Ctrl + E', 'Ctrl + M', 'Ctrl + R']
const help = { folder: 'library', packs: 'offline', silent: 'music', network: 'updates', playback: 'install', exit: 'wallpaper' }
const esc = str => str.replaceAll('&', '&amp;').replaceAll('"', '&quot;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
const wrap = text => esc(text).replace(/\b(Aozora\.exe|AozoraLibrary|library\.json|resources\.json|Resources|THIRD-PARTY-LICENSES\.txt|LICENSE|SHA-256)\b/g, '<code>$1</code>')

// All links are relative so the generated pages also work below a repository prefix.
export function renderPage(lang, page, copy, config, release, origin = repo) {
  const {nav, brand, character, download:d, changes:c, guide:g, faq:f} = copy
  const root = page === 'home' ? '../' : '../../'
  const url = (name, hash = '') => root + route(lang, name) + (hash ? '#' + hash : '')
  const asset = file => root + 'assets/' + file
  const button = (href, glyph, label, main = false) =>
    `<a class="action${main ? ' primary' : ''}" href="${href}">${icon(glyph)}${label}</a>`
  const related = (href, label) => `<a class="related" href="${href}">${label}${icon('next')}</a>`
  const languageLink = code => root + route(code, page)
  const scene = `<img class="azusa" width="1920" height="1080" fetchpriority="high" src="${root}media/azusa.png" alt="${esc(copy.image)}">`
  const version = esc(config.version)
  const packageURL = name => `${origin}/releases/download/${release.tag}/${name}`
  const download = () => button(packageURL(config.player), 'windows', copy.windows, true)
  const state = release ? d.ready : d.pending
  const intro = (label, line = '') => `<header class="page-intro"><h1>${label}</h1>${line ? `<p>${line}</p>` : ''}</header>`

  function navLinks(names) {
    return names.map(key => `<a href="${url(key)}"${key === page ? ' aria-current="page"' : ''}>${icon(key)}<span>${nav[key]}</span></a>`).join('')
  }
  function header() {
    const links = ['preview','download','changelog','faq']
    return `<a class="skip" href="#main">${copy.skip}</a>
    <header class="mast" id="top">
      <a class="brand" href="${url('home')}" aria-label="${brand} · ${nav.home}"${page === 'home' ? ' aria-current="page"' : ''}>
        <img width="44" height="44" src="${asset('aozora.svg')}" alt="">${brand}
      </a>
      <nav class="site-nav" aria-label="${copy.menu}">${navLinks(links)}</nav>
      <div class="utilities">
        <label class="language">${icon('globe')}<span>${languages[lang]}</span>${icon('down')}
          <select aria-label="${copy.language}">${Object.entries(languages).map(([id,name]) =>
            `<option lang="${id}" value="${languageLink(id)}"${id === lang ? ' selected' : ''}>${name}</option>`).join('')}</select>
        </label>
        <details class="compact">
          <summary aria-label="${copy.menu}">${icon('menu')}${icon('close')}</summary>
          <nav aria-label="${copy.menu}">${navLinks(['download','changelog','guide','faq'])}</nav>
        </details>
      </div>
    </header>`
  }

  function home() {
    return `<h1>${copy.headline[0]}${lang === 'en' ? ' ' : ''}<span>${copy.headline[1]}</span></h1>
      <div class="actions">${release ? download() + button(url('guide'),'guide',copy.start)
        : button(url('guide'),'guide',copy.start,true) + button(url('download'),'windows',nav.download)}</div>
      <p class="requirements">Windows x64 <span aria-hidden="true">·</span> <a href="${url('download')}">${copy.needs}</a></p>
      <a class="scene-link" href="${url('preview')}">
        <figure>${scene}<figcaption><strong>${character}</strong><span>${nav.preview}${icon('next')}</span></figcaption></figure>
      </a>`
  }

  function preview() {
    return `<div class="scene-heading">
        <a href="${url('home')}">${icon('back')}${nav.home}</a>
        <h1>${character}</h1>
        <button class="open-image" type="button">${icon('expand')}${copy.enlarge}</button>
      </div>
      <figure>
        <button type="button" class="still open-image" aria-label="${copy.enlarge} · ${character}">${scene}</button>
        <figcaption>${copy.caption}</figcaption>
      </figure>
      <div class="topics" role="tablist" aria-label="${nav.preview}">
        ${topics.map((topic,i) => `<button type="button" role="tab" id="tab-${topic}" aria-controls="${topic}" aria-selected="${i === 0}" tabindex="${i === 0 ? 0 : -1}">${icon(topic)}${copy.features[i][0]}</button>`).join('')}
      </div>
      ${topics.map((topic,i) => `<section role="tabpanel" aria-labelledby="tab-${topic}" id="${topic}"${i ? ' hidden' : ''}>
        <p>${copy.features[i][1]}</p>${related(url('guide',topic),copy.learn)}</section>`).join('')}
      <dialog id="lightbox" aria-labelledby="image-title">
        <div class="bar"><strong id="image-title">${character}</strong>
          <button type="button" class="zoom" aria-pressed="false" aria-label="${copy.actual}" data-fit="${copy.fit}" data-actual="${copy.actual}">1:1</button>
          <button type="button" class="dismiss" aria-label="${copy.close}" autofocus>${icon('close')}</button>
        </div>
        <div class="photo" tabindex="0" role="group" aria-label="${copy.zoomHelp}">${scene}</div>
        <p>${copy.zoomHelp}</p>
      </dialog>`
  }

  function downloads() {
    return `${intro(nav.download)}
      <section class="player-sheet">
        <div class="player-name">${icon('windows')}<div><h2>${d.player}</h2>
          <p class="file-version">Aozora ${version} · x64</p></div></div>
        <span class="state">${state}</span>
        <p>${d.note} ${release ? '' : d.before}</p>
        <div class="actions">${release ? download() : button(url('guide','install'),'guide',copy.start,true)}
          ${release ? related(url('guide','install'),copy.start) : ''}${related(url('changelog'),nav.changelog)}</div>
        ${release ? `<code class="checksum">SHA-256 · ${release.files[config.player].hash}</code>` : ''}
      </section>
      <section class="files">
        <h2>${d.bundle}</h2>
        ${[[config.source,'code',d.source,d.sourceNote],[config.checksums,'check',d.sums,d.sumsNote]].map(([name,glyph,title,note]) =>
          `<div class="file">${icon(glyph)}<div><h3>${title}</h3><p>${note}</p>
          ${release ? `<code>${name}</code>` : ''}</div>
          ${release ? `<a class="file-link" aria-label="${title}" href="${packageURL(name)}">${icon('download')}</a>` : `<span>${d.pending}</span>`}</div>`).join('')}
      </section>
      <section id="verify" class="text-block"><h2>${d.verify}</h2><p>${d.check}</p>
        <pre><code>Get-FileHash .\\${config.player} -Algorithm SHA256
Get-FileHash .\\${config.source} -Algorithm SHA256</code></pre><p>${d.integrity}</p>
      </section>
      <section id="license" class="text-block"><h2>${d.license}</h2>
        <p>${d.terms}</p><p>${d.others}</p><p>${wrap(d.notices)}</p>
        <p>${d.from}</p>
        ${release ? `<a class="related" href="${origin}">${d.repository}${icon('external')}</a>` : `<p class="repo">${d.planned} <code>${repo}</code></p>`}
      </section>
      <section id="privacy" class="text-block"><h2>${d.privacy}</h2><p>${d.privacyText}</p></section>`
  }

  function changelog() {
    return `${intro(nav.changelog,release ? c.live : c.intro)}
      <article class="release">
        <header><h2>Aozora ${version}</h2><span class="state">${release ? c.published : c.next}</span></header>
        ${c.items.map(([title,note],i) => `<section><span>${icon(['music','wallpaper','check'][i])}</span>
          <div><h3>${title}</h3><p>${note}</p></div></section>`).join('')}
        <aside><h3>${c.upgrade}</h3><p>${c.warning}</p></aside>
        <div class="actions">${button(url('download'),'windows',nav.download,true)}
        ${release ? related(origin + '/releases/tag/' + release.tag,c.notes) : related(url('guide','updates'),g.sections.updates[0])}</div>
      </article>`
  }

  function guide() {
    const sections = Object.entries(g.sections)
    const extra = {
      install: related(url('download','verify'),d.verify),
      offline: related(url('faq','packs'),f.items.packs[0]),
      prepare: related(url('faq','folder'),f.items.folder[0]),
      updates: `<p>${g.updateSteps}</p>`,
      shortcuts: `<dl class="keys">${keys.map((key,i) => `<div><dt><kbd>${key}</kbd></dt><dd>${g.keys[i]}</dd></div>`).join('')}</dl>`,
      safety: related(url('download','privacy'),d.privacy)
    }
    return `${intro(nav.guide,g.intro)}
      <div class="manual">
        <nav aria-label="${copy.contents}"><h2>${copy.contents}</h2>
        ${sections.map(([id,[title]]) => `<a href="#${id}">${title}</a>`).join('')}</nav>
        <article>${sections.map(([id,[title,note]]) =>
          `<section id="${id}"><h2>${title}</h2><p>${wrap(note)}</p>${extra[id] || (topics.includes(id) ? related(url('preview',id),nav.preview) : '')}</section>`).join('')}</article>
      </div>`
  }

  function faq() {
    return `${intro(nav.faq,f.intro)}
      <div class="questions">
        ${Object.entries(f.items).map(([id,[title,note]]) => `<details id="${id}">
          <summary>${title}${icon('plus')}</summary>
          <div class="answer"><p>${wrap(note)}</p><div class="answer-actions">
            ${related(url('guide',help[id]),f.more)}
            <button class="share" type="button" data-copied="${f.copied}" data-manual="${f.manual}">${icon('link')}<span>${f.share}</span></button>
          </div><div class="share-result" role="status"></div></div>
        </details>`).join('')}
      </div>
      <div class="actions">${button(url('guide'),'guide',nav.guide,true)}</div>`
  }

  const title = page === 'home' ? copy.title : nav[page]
  const main = { home, preview, download: downloads, changelog, guide, faq }[page]
  return `<!doctype html>
<html lang="${lang}">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="theme-color" content="#e5f5ff">
  <meta name="description" content="${esc(copy.description)}">
  ${release ? '' : '<meta name="robots" content="noindex, nofollow">'}
  <title>${title} · ${brand}</title>
  ${Object.keys(languages).map(id=>`<link rel="alternate" hreflang="${id}" href="${languageLink(id)}">`).join('\n  ')}
  <link rel="icon" href="${asset('aozora.svg')}">
  <link rel="stylesheet" href="${asset('site.css')}">
  <script defer src="${asset('site.js')}"></script>
</head>
<body class="${page}">
  ${header()}
  <main id="main">${main()}</main>
  <footer>
    <nav aria-label="${copy.menu}">${routes.filter(k=>k!==page).map(k=>`<a href="${url(k)}">${nav[k]}</a>`).join('')}
      <a href="${url('download','license')}">${d.license}</a>
      <a href="${url('download','privacy')}">${d.privacy}</a></nav>
    <div><p>${copy.disclaimer}</p><a href="#top" aria-label="${copy.top}">${icon('up')}</a></div>
  </footer>
</body>
</html>\n`
}
