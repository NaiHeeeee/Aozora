// SPDX-License-Identifier: MPL-2.0
'use strict'

const one = query => document.querySelector(query)
const all = query => [...document.querySelectorAll(query)]
const language = one('.language select')
const still = one('picture .azusa')
if (still) {
  const fallback = () => still.parentElement.querySelector('source')?.remove()
  still.addEventListener('error', fallback, { once: true })
  if (still.complete && !still.naturalWidth) fallback()
}
if (document.body.classList.contains('download') && ['#license', '#privacy'].includes(location.hash)) {
  location.replace('../' + location.hash.slice(1) + '/')
}
language.addEventListener('change', () => {
  const target = new URL(language.value, location.href)
  target.hash = location.hash
  location.assign(target.href)
})
const menu = one('.compact')
window.addEventListener('pageshow', () => {
  language.selectedIndex = [...language.options].findIndex(o => o.defaultSelected)
  menu.open = false
})
document.addEventListener('click', e => {
  if (menu.open && !e.target.closest('.compact summary')) menu.open = false
})
document.addEventListener('focusin', e => {
  if (!menu.contains(e.target)) menu.open = false
})
document.addEventListener('keydown', e => {
  if (e.key === 'Escape' && menu.open) {
    menu.open = false
    menu.querySelector('summary').focus()
  }
})

function bindPreview() {
  const tabs = all('[role="tab"]')
  function select(tab, move) {
    const previous = tabs.find(item => item.getAttribute('aria-selected') === 'true')
    if (previous && previous !== tab) {
      tab.style.setProperty('--tab-from', (previous.offsetLeft - tab.offsetLeft) + 'px')
      tab.style.setProperty('--tab-ratio', previous.offsetWidth / tab.offsetWidth)
      tab.classList.add('switched')
    }
    for (const item of tabs) {
      const active = item === tab
      item.setAttribute('aria-selected', String(active))
      item.tabIndex = active ? 0 : -1
      document.getElementById(item.getAttribute('aria-controls')).hidden = !active
    }
    if (move) {
      tab.focus({preventScroll:true})
      history.replaceState(null, '', '#' + tab.getAttribute('aria-controls'))
    }
  }
  const fromURL = () => select(tabs.find(t => t.getAttribute('aria-controls') === location.hash.slice(1)) || tabs[0], false)
  fromURL()
  window.addEventListener('hashchange', fromURL)
  tabs.forEach((tab,i) => {
    tab.addEventListener('click', () => select(tab, true))
    tab.addEventListener('keydown', event => {
      const index = {ArrowLeft: (i + tabs.length - 1) % tabs.length, ArrowRight: (i+1) % tabs.length, Home: 0, End: tabs.length-1}[event.key]
      if (index == null) return
      event.preventDefault()
      select(tabs[index], true)
    })
  })

  const dialog = one('#lightbox')
  const photo = one('.photo')
  const zoom = one('.zoom')
  const hint = dialog.querySelector('[role="status"]')
  const preview = new Image()
  preview.className = 'azusa'
  preview.alt = still.alt
  preview.onerror = () => {
    if (preview.src !== still.src) preview.src = still.src
    else hint.textContent = hint.dataset.error
  }
  let original
  let opener
  let drag
  function showPreview() {
    if (!dialog.open || original || !still.complete) return
    if (!still.naturalWidth) {
      hint.textContent = hint.dataset.error
      return
    }
    if (preview.src !== still.currentSrc) preview.src = still.currentSrc
    if (!photo.firstChild) photo.append(preview)
  }
  still.addEventListener('load',showPreview)
  still.addEventListener('error',showPreview)
  function magnify(active) {
    hint.textContent = photo.getAttribute('aria-label')
    photo.classList.toggle('native',active)
    zoom.setAttribute('aria-pressed', String(active))
    zoom.setAttribute('aria-label', active ? zoom.dataset.fit : zoom.dataset.actual)
    zoom.textContent = active ? zoom.dataset.fit : '1:1'
    if (active) {
      if (!original && (preview.src !== still.src || (preview.complete && !preview.naturalWidth))) {
        photo.setAttribute('aria-busy','true')
        original = new Image()
        original.className = 'azusa'
        original.alt = still.alt
        original.onload = () => {
          photo.replaceChildren(original)
          photo.removeAttribute('aria-busy')
        }
        original.onerror = () => {
          original = null
          photo.removeAttribute('aria-busy')
          showPreview()
          if (photo.classList.contains('native')) {
            magnify(false)
            hint.textContent = hint.dataset.error
          }
        }
        original.src = still.src
      }
      photo.scrollLeft = 0
      photo.scrollTop = 0
      photo.focus({preventScroll:true})
    }
  }
  // Before enhancement these links open the high-resolution image directly.
  all('.open-image').forEach(trigger => {
    trigger.addEventListener('click', event => {
      if (!dialog.showModal || event.ctrlKey || event.metaKey || event.altKey || event.shiftKey) return
      event.preventDefault()
      opener = trigger
      dialog.showModal()
      magnify(false)
      showPreview()
    })
    trigger.addEventListener('keydown', event => {
      if (event.key === ' ') {
        event.preventDefault()
        trigger.click()
      }
    })
  })
  one('.dismiss').addEventListener('click', () => dialog.close())
  dialog.addEventListener('click', event => {
    if (event.target !== dialog) return
    const r = dialog.getBoundingClientRect()
    if (event.clientX < r.left || event.clientX > r.right || event.clientY < r.top || event.clientY > r.bottom) dialog.close()
  })
  dialog.addEventListener('close', () => {
    drag = null
    magnify(false)
    opener.focus({ preventScroll:true })
  })
  zoom.addEventListener('click', () => magnify(!photo.classList.contains('native')))
  photo.addEventListener('pointerdown', event => {
    if (!photo.classList.contains('native') || event.button !== 0) return
    drag = [event.clientX + photo.scrollLeft, event.clientY + photo.scrollTop]
    photo.setPointerCapture(event.pointerId)
  })
  photo.addEventListener('pointermove', event => {
    if (!drag || !photo.hasPointerCapture(event.pointerId)) return
    photo.scrollTo(drag[0]-event.clientX,drag[1]-event.clientY)
  })
  photo.addEventListener('lostpointercapture', () => { drag = null })
  // A fast drag is handled above. Do not let a second, native fling consume the next tap.
  photo.addEventListener('touchmove', event => {
    if (drag && event.cancelable) event.preventDefault()
  }, {passive:false})
  photo.addEventListener('dragstart', event => event.preventDefault())
  photo.addEventListener('keydown', event => {
    const offset = { ArrowRight:[88,0], ArrowLeft:[-88,0], ArrowUp:[0,-88], ArrowDown:[0,88] }[event.key]
    if (offset && photo.classList.contains('native')) {
      event.preventDefault()
      photo.scrollBy(...offset)
    }
  })
}

function bindFAQ() {
  const details = all('.questions details')
  const reveal = () => {
    const current = details.find(el => el.id === location.hash.slice(1))
    if (!current) return
    current.open = true
    current.scrollIntoView({block:'nearest'})
  }
  reveal()
  window.addEventListener('hashchange', reveal)
  details.forEach(row => {
    row.querySelector('summary').addEventListener('click', () => {
      const target = new URL(location.href)
      target.hash = row.open ? '' : row.id
      history.replaceState(null, '', target)
    })
    const share = row.querySelector('.share')
    const result = row.querySelector('.share-result')
    share.addEventListener('click', async () => {
      const url = new URL(location.href)
      url.hash = row.id
      history.replaceState(null, '', url)
      try {
        await navigator.clipboard.writeText(url.href)
        result.textContent = share.dataset.copied
      } catch {
        const input = document.createElement('input')
        input.value = url.href
        input.readOnly = true
        input.setAttribute('aria-label',share.dataset.manual)
        result.replaceChildren(share.dataset.manual, input)
        input.select()
      }
    })
    row.addEventListener('toggle', () => { if (!row.open) result.replaceChildren() })
  })
}

if (one('#lightbox')) bindPreview()
if (one('.questions')) bindFAQ()
if (one('.manual')) {
  const links = all('.manual nav a')
  const sections = links.map(link => document.getElementById(link.hash.slice(1)))
  let positions, current, frame
  function currentSection() {
    frame = 0
    const y = scrollY
    positions ??= sections.map(section => section.getBoundingClientRect().top + y)
    // Several final chapters can share the same maximum scroll position.
    const active = document.documentElement.scrollHeight - y - innerHeight < 2
      ? links.find((link,i) => link.hash === location.hash && positions[i] >= y - 1) || links.at(-1)
      : links.findLast((link,i) => positions[i] < y + 150) || links[0]
    if (active === current) return
    current?.removeAttribute('aria-current')
    active.setAttribute('aria-current','location')
    current = active
  }
  function schedule() {
    frame ||= requestAnimationFrame(currentSection)
  }
  function remeasure() {
    positions = null
    schedule()
  }
  window.addEventListener('scroll', schedule, { passive:true })
  window.addEventListener('hashchange', schedule)
  window.addEventListener('resize', remeasure)
  const observer = new ResizeObserver(remeasure)
  observer.observe(one('.manual'))
  observer.observe(one('.page-intro'))
  currentSection()
}

// Keep pointer rendering off the critical path. The controls work independently.
const motion = matchMedia('(prefers-reduced-motion: no-preference)')
function loadPointer() {
  if (!motion.matches) return
  motion.removeEventListener('change', loadPointer)
  requestAnimationFrame(() => setTimeout(() => {
    import('./pointer.js').catch(() => {
      // Leave native click targets and CSS feedback usable if the module is offline.
    })
  }, 0))
}
motion.addEventListener('change', loadPointer)
loadPointer()
