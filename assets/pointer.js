// SPDX-License-Identifier: MPL-2.0
// Aozora 1.0.0 LocalCursor, ClickFeedback, TouchGlow and AozoraPointer.
// Copyright (c) 2026 NaiHe
;(() => {
  'use strict'

  // Each instance is a pulse, a shard or a segment in viewport CSS pixels.
  const vertex = `#version 300 es
    layout(location=0) in vec4 originAxis;
    layout(location=1) in vec4 shape;
    layout(location=2) in vec4 params;
    uniform vec2 viewport;
    out vec2 p;
    flat out vec4 geom;
    flat out vec4 info;
    void main() {
      vec2 axis = originAxis.zw;
      p = mix(vec2(-shape.y), vec2(shape.x + shape.y, shape.y),
              vec2(gl_VertexID & 1, gl_VertexID >> 1));
      vec2 pixel = originAxis.xy + axis * p.x + vec2(-axis.y, axis.x) * p.y;
      gl_Position = vec4((pixel * 2. / viewport - 1.) * vec2(1., -1.), 0., 1.);
      geom = shape;
      info = params;
    }`

  const fragment = `#version 300 es
    precision highp float;
    in vec2 p;
    flat in vec4 geom;
    flat in vec4 info;
    uniform vec4 arcs;
    uniform float scale;
    out vec4 pixel;

    float sat(float x) { return clamp(x, 0., 1.); }
    float fill(float d) { return sat(.5 - d / max(1., fwidth(d))); }

    vec4 pulse() {
      float age = info.y;
      float r = length(p);
      float edge = r - geom.z;
      float alpha = sat((1. - age * 3.) / .891);
      vec3 tint = mix(vec3(1.), vec3(61.,100.,255.) / 255., sat(age * .6 / .0241));
      vec3 disk = min(vec3(1.), tint * vec3(1.37,1.35,1.37));
      float d = max(edge, 0.);
      float halo = .26 * exp2(-d / 3.9) + .068 * sqrt(scale) * exp2(-d / 16.);
      float core = fill(edge) * alpha;

      vec2 dir = vec2(p.x, -p.y) / max(.001, r);
      float reach = smoothstep(0., .2, age) * pow(sat((1. - age) / .8), 2.);
      float cut = cos(1.95 * reach);
      vec2 alignment = vec2(dot(dir,arcs.xy), dot(dir,arcs.zw));
      vec2 taper = clamp((alignment - cut) / max(.001, 1. - cut), 0., 1.);
      float orbit = 49.8 - 28.8 * pow(1. - age, 3.4);
      vec2 radial = abs(r - (orbit + vec2(-.7,.9)) * scale);
      vec2 mask = smoothstep(vec2(0.), vec2(.4), taper) * sat(reach * 5.);
      vec2 line = clamp(.5 + (.95 + age) * scale * sqrt(taper) - radial, 0., 1.) * mask;
      float rim = max(line.x, line.y);
      vec3 ring = mix(vec3(.075,1.,1.), vec3(0.,.56,1.), age);
      float shine = .08 * dot(mask, exp2(-radial / 2.8));
      vec3 light = alpha * disk * halo + ring * shine;
      return vec4(mix(disk * core, ring, rim) + light, sat(mix(core, 1., rim) + .55 * (halo * alpha + shine)));
    }

    vec4 triangle() {
      float y = p.y * sign(geom.z);
      float radius = abs(geom.z);
      float solid = fill(max(-y, .8660254 * abs(p.x) + .5 * y) - radius);
      float light = .24 * exp2(-max(0.,length(p) - radius) / (3.5 * sqrt(scale))) * sat(radius / 3.);
      vec3 ice = mix(vec3(1.), vec3(95.,197.,255.) / 255., sat((info.y - .182) / .1));
      return vec4(ice * (solid + light), sat(solid + .65 * light)) * info.z;
    }

    vec4 ribbon() {
      float span = geom.x;
      float u = sat(p.x / span);
      float t = mix(info.y, info.z, u);
      float radius = mix(geom.z, geom.w, u);
      float shift = .042 * sat((radius - .8) / 1.18);
      float green = pow(sat((.625 + shift - t) / .43), 1.7);
      float blue = pow(sat((.806 + shift - t) / .435), 3.2) * sat((.686 - t) / .06);
      vec3 color = vec3(0.,green,blue);
      bool head = info.y == 0.;
      float edge = length(vec2(head ? min(p.x, 0.) : 0., p.y)) - radius;
      float start = head ? 1. : smoothstep(-1.,1.,p.x);
      float core = fill(edge) * (start - smoothstep(-1.,1.,p.x - span));
      vec3 width = vec3(4.,12.,48.);
      vec3 w = smoothstep(-width,width,vec3(p.x)) - smoothstep(-width,width,vec3(p.x - span));
      float d = max(0.,abs(p.y) - 3.5);
      float glow = .17 * pow(sat(1.75 - abs(p.y) * .5),1.55) * w.x;
      glow += .04 * exp2(-d / 3.8) * w.y + .012 * exp2(-d / 14.5) * w.z;
      glow *= (.47 + 3.62 * smoothstep(.89,2.29,radius)) * smoothstep(.3,1.,blue);
      float fade = sat(2. * radius) * (1. - smoothstep(.57,.686,t));
      // The client adds light to a scene. Reduce opacity with luminance so
      // the disappearing end doesn't leave a black edge on white paper.
      return vec4(color * (core + glow), sat(core * max(green,blue) + glow * .52)) * fade;
    }
    void main() {
      if (info.x == 0.) pixel = pulse();
      else if (info.x == 1.) pixel = triangle();
      else pixel = ribbon();
    }`

  function createRenderer(canvas) {
    const gl = canvas.getContext('webgl2', { alpha:true, antialias:false, depth:false, powerPreference:'low-power' })
    if (!gl) return null
    const program = gl.createProgram()
    for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
      const shader = gl.createShader(type)
      gl.shaderSource(shader, source)
      gl.compileShader(shader)
      gl.attachShader(program, shader)
      gl.deleteShader(shader)
    }
    gl.linkProgram(program)
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
      gl.deleteProgram(program)
      return null
    }
    gl.useProgram(program)
    gl.enable(gl.BLEND)
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA)
    const viewport = gl.getUniformLocation(program, 'viewport')
    const arcs = gl.getUniformLocation(program, 'arcs')
    const scale = gl.getUniformLocation(program, 'scale')
    const buffer = gl.createBuffer()
    gl.bindBuffer(gl.ARRAY_BUFFER, buffer)
    const data = new Float32Array(12 * 512)
    gl.bufferData(gl.ARRAY_BUFFER, data.byteLength, gl.DYNAMIC_DRAW)
    for (let i = 0; i < 3; i++) {
      gl.enableVertexAttribArray(i)
      gl.vertexAttribPointer(i, 4, gl.FLOAT, false, 48, i * 16)
      gl.vertexAttribDivisor(i, 1)
    }
    let count = 0
    function flush() {
      if (!count) return
      gl.bufferSubData(gl.ARRAY_BUFFER, 0, data, 0, count)
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, count / 12)
      count = 0
    }
    return {
      resize(w, h) {
        const density = Math.min(devicePixelRatio, 2, Math.sqrt(3686400 / (w * h)))
        canvas.width = Math.round(w * density)
        canvas.height = Math.round(h * density)
        gl.viewport(0, 0, canvas.width, canvas.height)
        gl.uniform2f(viewport, w, h)
        gl.uniform1f(scale, h / 720)
      },
      clear() { gl.clear(gl.COLOR_BUFFER_BIT) },
      rotate(a, b) { gl.uniform4f(arcs, Math.cos(a), Math.sin(a), Math.cos(b), Math.sin(b)) },
      quad(x, y, dx, dy, length, padding, r0, r1, kind, t0, t1) {
        if (count === data.length) flush()
        data[count++] = x; data[count++] = y; data[count++] = dx; data[count++] = dy
        data[count++] = length; data[count++] = padding; data[count++] = r0; data[count++] = r1
        data[count++] = kind; data[count++] = t0; data[count++] = t1; count++
      },
      flush
    }
  }

  const clamp = t => Math.max(0, Math.min(1,t))
  const smooth = t => clamp(t) ** 2 * (3 - 2 * clamp(t))
  const random = (a,b) => a + Math.random() * (b - a)
  const blink = [.288,.365,.471,.574,.668,.756,.853]
  const shards = Array.from({length:54}, () => ({}))
  const path = [], spare = [], bends = [], stack = [], curve = []
  let gpu, height, width, phase, spread, start, x0, y0, remainder, shardCount
  const interval = 1000 / 60
  let pointer = null, touch = false, frame = 0, nextDraw = 0, movingCount = 0

  function emit(x, y, angle, time, moving) {
    const shard = shards[shardCount++]
    shard.moving = moving
    if (moving) movingCount++
    const scale = height * .154
    const distance = scale * (moving ? .15 : .3)
    const speed = scale * (moving ? random(.2,.3) : random(.3,.4))
    const dx = Math.cos(angle), dy = -Math.sin(angle)
    shard.x = x + dx * distance
    shard.y = y + dy * distance
    shard.vx = speed * dx
    shard.vy = speed * dy
    shard.at = time
    shard.life = moving ? random(200,400) : random(600,700)
    shard.size = scale * random(.087,.156) * (Math.random() < .5 ? 1 : -1)
  }

  function particles(now) {
    for (let i = shardCount - 1; i >= 0; i--) {
      const s = shards[i]
      const elapsed = now - s.at
      const t = elapsed / s.life
      if (t >= 1) {
        if (s.moving) movingCount--
        shards[i] = shards[--shardCount]
        shards[shardCount] = s
        continue
      }
      const size = s.size * smooth(t / .154) * (1 - clamp((t - .154) / .846) ** 2)
      if (Math.abs(size) < .5) continue
      let alpha = 1
      for (let j = 1; j < blink.length; j++) {
        if (t >= blink[j]) continue
        const v = clamp((t - blink[j - 1]) / (blink[j] - blink[j - 1]))
        alpha = j % 2 ? 1 - v : v
        break
      }
      gpu.quad(s.x + s.vx * elapsed / 1000, s.y + s.vy * elapsed / 1000,
        1,0,0, Math.abs(size) * .6 + 34, size * .289,0, 1,t,alpha)
    }
  }

  function clearPath() {
    while (path.length) spare.push(path.pop())
  }

  function sample(x, y, at) {
    const prev = path.at(-1)
    if (prev) {
      at = Math.max(prev.at, at)
      const dx = x - prev.x, dy = y - prev.y
      const length = Math.hypot(dx,dy)
      if (length <= .25) return
      // Space particles by distance, independent of event rate.
      const step = height * .1
      const count = Math.floor((length + remainder) / step)
      for (let i = 1; i <= count && movingCount < 50; i++) {
        const u = (i * step - remainder) / length
        emit(prev.x + u * dx, prev.y + u * dy, random(0,Math.PI * 2), at, true)
      }
      remainder += length - count * step
      if (at - prev.at >= 200 && prev.until > prev.at) {
        while (path.length > 1) spare.push(path.shift())
        prev.at = prev.until = at
      }
    }
    if (path.length === 256) spare.push(path.shift())
    const point = spare.pop() || {}
    point.x = x; point.y = y; point.at = point.until = at
    path.push(point)
  }

  // Simplify subpixel stair-steps without changing the time samples or cutting corners.
  function findBends() {
    bends.length = 0
    let i = path.length - 1
    bends.push(path[i])
    stack.push(0)
    while (stack.length) {
      const end = stack.at(-1)
      const a = path[i], b = path[end]
      const dx = b.x - a.x, dy = b.y - a.y, length2 = dx * dx + dy * dy
      let tolerance = .25, split = -1
      for (let j = i - 1; j > end; j--) {
        const p = path[j]
        if (p.until - p.at > 24) { split = j; break }
        const x = p.x - a.x, y = p.y - a.y
        const k = length2 ? clamp((x * dx + y * dy) / length2) : 0
        const error = (x - dx * k) ** 2 + (y - dy * k) ** 2
        if (error > tolerance) { split = j; tolerance = error }
      }
      if (split >= 0) stack.push(split)
      else {
        bends.push(b)
        i = stack.pop()
      }
    }
  }

  function trail(now) {
    const cut = now - 200
    while (path.length > 1 && path[1].at <= cut) spare.push(path.shift())
    if (path.length < 2) return false
    const first = path[0], next = path[1], head = path.at(-1)
    if (first.until < cut) {
      const u = (cut - first.until) / (next.at - first.until)
      first.x += (next.x - first.x) * u
      first.y += (next.y - first.y) * u
      first.at = first.until = cut
    }
    const radius = Math.min(5, Math.max(2, height / 288)) * .5
    const r = radius * (1 - smooth((now - head.at) / 200))
    if (r < .02) return false
    findBends()
    let count = 0, length = 0
    function add(x, y, width) {
      const prev = curve[count - 1]
      if (count) length += Math.hypot(x - prev.x, y - prev.y)
      const v = curve[count] ??= {}
      v.x = x; v.y = y; v.r = width; v.distance = length
      count++
    }
    // Round locally with quadratic arcs. A reversal keeps its tip and a pause
    // fades along the old stroke without dimming the newly moving head.
    add(head.x, head.y, r)
    let taper = r
    for (let i = 1; i < bends.length - 1; i++) {
      const a = bends[i-1], p = bends[i], b = bends[i+1]
      if (p.until - p.at > 24) taper = radius * (1 - smooth((now - p.at) / 200))
      const da = Math.hypot(a.x - p.x, a.y - p.y), db = Math.hypot(b.x - p.x, b.y - p.y)
      if (!da || !db) continue
      const ax = (a.x - p.x) / da, ay = (a.y - p.y) / da
      const bx = (b.x - p.x) / db, by = (b.y - p.y) / db
      const dot = ax * bx + ay * by
      const bend = Math.min(height * .03, .45 * da, .45 * db) * (1 - smooth(dot / .95))
      if (dot < -.995 || bend < .25) { add(p.x,p.y,taper); continue }
      const steps = Math.max(6, Math.ceil(2 * Math.sqrt(bend * Math.hypot(ax + bx,ay + by))))
      for (let j = 0; j <= steps; j++) {
        const t = j / steps, u = bend * (1 - t) ** 2, v = bend * t * t
        add(p.x + ax * u + bx * v, p.y + ay * u + by * v, taper)
      }
    }
    if (first.until - first.at > 24) taper *= smooth((cut - first.at) / (first.until - first.at))
    add(first.x, first.y, taper)
    for (let i = 1; i < count && curve[i-1].distance < .686 * length; i++) {
      const a = curve[i-1], b = curve[i], span = b.distance - a.distance
      if (!span) continue
      gpu.quad(a.x,a.y,(b.x - a.x)/span,(b.y - a.y)/span,span,48,a.r,b.r,2,a.distance/length,b.distance/length)
    }
    return true
  }

  const reduced = matchMedia('(prefers-reduced-motion: reduce)')
  const canvas = document.createElement('canvas')
  canvas.className = 'pointer-fx'
  canvas.setAttribute('aria-hidden','true')
  canvas.hidden = true
  let unavailable = false, pulse

  function prepare() {
    if (gpu || unavailable || reduced.matches || document.hidden) return
    gpu = createRenderer(canvas)
    if (!gpu) unavailable = true
    else document.body.append(canvas)
  }

  function reset() {
    pointer = null
    touch = false
    if (frame) cancelAnimationFrame(frame)
    frame = 0
    clearPath()
    shardCount = movingCount = 0
    canvas.hidden = true
    pulse?.remove()
  }

  function schedule() {
    frame ||= requestAnimationFrame(draw)
  }

  function draw(now) {
    frame = 0
    // Keep fractional frame time on 90/144 Hz displays, never catch up after a stall.
    if (now + .5 < nextDraw) { schedule(); return }
    nextDraw = (now - nextDraw >= interval ? now : nextDraw) + interval
    gpu.clear()
    const elapsed = Math.max(0,now - start)
    if (elapsed < 600) {
      const age = elapsed / 1000
      const angle = phase - age * (10 - age * 4)
      const scale = height / 720
      const radius = (38.2 - 25.3 * clamp(1 - age / .2) ** 3) * scale
      gpu.rotate(angle,angle + spread + age)
      gpu.quad(x0,y0,1,0,0,54 * scale + 102,radius,0,0,elapsed / 600,0)
    }
    particles(now)
    if (pointer !== null) {
      const last = path.at(-1)
      if (now - last.at > 16) last.until = now
    }
    const moving = trail(now)
    gpu.flush()
    if (elapsed < 600 || shardCount || moving) schedule()
    else canvas.hidden = true
  }

  function fallback(x,y) {
    pulse?.remove()
    pulse = document.createElement('span')
    pulse.className = 'tap-pulse'
    pulse.setAttribute('aria-hidden','true')
    pulse.style.left = x + 'px'
    pulse.style.top = y + 'px'
    pulse.addEventListener('animationend', event => event.target.remove(), {once:true})
    document.body.append(pulse)
  }

  // A zoomed page needs horizontal panning as well as vertical scrolling.
  const viewport = window.visualViewport
  const main = document.querySelector('main')
  function touchMode() {
    main.classList.toggle('touch-strokes', viewport.scale === 1)
    if (touch) reset()
  }
  if (viewport) {
    viewport.addEventListener('resize',touchMode)
    touchMode()
  }

  function down(event) {
    if (!event.isPrimary || (pointer !== null && pointer !== event.pointerId)) { reset(); return }
    if (event.button !== 0 || reduced.matches || document.hidden ||
        (event.pointerType === 'touch' && viewport?.scale > 1) ||
        event.target.closest?.('dialog, input, select, textarea, [contenteditable]')) return
    reset()
    prepare()
    pointer = event.pointerId
    touch = event.pointerType === 'touch'
    x0 = event.clientX
    y0 = event.clientY
    if (!gpu) { fallback(x0,y0); return }
    const w = document.documentElement.clientWidth, h = document.documentElement.clientHeight
    if (w !== width || h !== height) {
      width = w; height = h
      gpu.resize(w,h)
    }
    phase = random(0,Math.PI * 2)
    spread = random(1.8,4.5)
    remainder = 0
    nextDraw = 0
    start = performance.now()
    sample(x0,y0,start)
    for (let i = 0; i < 4; i++) emit(x0,y0,phase + i * Math.PI / 2 + random(-.65,.65),start,false)
    canvas.hidden = false
    schedule()
  }

  function move(event) {
    if (pointer !== event.pointerId || !gpu) return
    if (!(event.buttons & 1)) { pointer = null; return }
    const events = event.getCoalescedEvents?.()
    if (events?.length) {
      for (const item of events) sample(item.clientX,item.clientY,item.timeStamp)
    } else sample(event.clientX,event.clientY,event.timeStamp)
    if (!frame && path.length > 1) {
      canvas.hidden = false
      schedule()
    }
  }

  function up(event) {
    if (pointer !== event.pointerId) return
    if (gpu) {
      sample(event.clientX,event.clientY,event.timeStamp)
      if (path.length > 1) {
        canvas.hidden = false
        schedule()
      }
    }
    pointer = null
  }

  // Observe gestures without capturing them or interfering with scrolling and pinch zoom.
  const listen = (type, listener) => window.addEventListener(type, listener, {passive:true, capture:true})
  listen('pointerdown',down)
  listen('pointermove',move)
  listen('pointerup',up)
  listen('pointercancel',reset)
  listen('pointerout', event => { if (!event.relatedTarget && pointer === event.pointerId) reset() })
  listen('scroll', () => { if (touch) reset() })
  listen('resize',reset)
  window.addEventListener('blur',reset)
  window.addEventListener('pagehide',reset)
  document.addEventListener('visibilitychange',reset)
  reduced.addEventListener('change',reset)
  canvas.addEventListener('webglcontextlost', event => {
    event.preventDefault()
    reset()
    gpu = null
    unavailable = true
  })
  canvas.addEventListener('webglcontextrestored', () => {
    unavailable = false
    width = height = 0
  })
  window.addEventListener('pointermove', () => {
    if (window.requestIdleCallback) requestIdleCallback(prepare)
  }, {once:true, passive:true})
})()
