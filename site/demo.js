// Generate a repeatable mountain panorama with a rough, print-like edge.
let seed = 109
function random() {
  seed = seed * 16807 % 2147483647
  return seed / 2147483647
}
const ridges = [
  ['#f7ac78', [134,174,120,162,194,228,241,260,210,172,121,156,98]],
  ['#ed8351', [178,205,191,241,254,301,310,256,247,202,174,221,185]],
  ['#cf5431', [224,243,302,279,343,333,370,333,303,318,245,223,241]],
  ['#963722', [294,321,344,376,362,400,423,417,367,342,332,281,266]],
  ['#532821', [365,379,421,440,451,465,475,438,427,417,395,361,338]]
]
function ridge([color, heights], layer) {
  let path = 'M0 500'
  let noise = 0
  for (let x = 0; x < 1440; x += 2) {
    const i = Math.floor(x / 120)
    noise = noise * .9 + (random() - .5) * 7
    const y = Math.round(heights[i] + (heights[i+1] - heights[i]) * (x % 120) / 120 + noise)
    path += 'L' + x + ' ' + y
    if (layer >= 3 && random() < .4) {
      const h = Math.round((layer === 4 ? 45 : 12) * random()) + 4
      path += 'l-4 0 5 -' + h + ' 5 ' + h
    }
  }
  return '<path fill="' + color + '" d="' + path + 'L1440 500Z"/>'
}
document.querySelector('header').insertAdjacentHTML('afterbegin', `
  <svg class="scene" aria-hidden="true" viewBox="0 0 1440 500" preserveAspectRatio="none">

    ${ridges.map(ridge).join('')}
    <filter id="paper"><feTurbulence baseFrequency=".55" numOctaves="3" stitchTiles="stitch"/></filter>
    <rect width="100%" height="100%" filter="url(#paper)" opacity=".14"/>
  </svg>`)

const profiles = [
  ['Personal', 'Plus', 18, '42m', 54, '3d 2h'],
  ['Studio', 'Pro', 92, '4h 18m', 81, '5d 7h'],
  ['Side projects', 'Plus', 64, '2h 06m', 37, '1d 9h']
]
const list = document.querySelector('#accounts')
const statusLine = document.querySelector('[role=status]')
let active = 0

function meter(value, reset, label) {
  return `<div class="meter ${value < 20 ? 'low' : ''}">
    ${value}%<progress max="100" value="${value}" aria-label="${label} remaining"></progress>
    <small>Resets in <bdi>${reset}</bdi></small></div>`
}

profiles.forEach(([name, plan, hours, next, week, weeklyReset], index) => {
  const row = document.createElement('div')
  row.className = 'grid row'
  row.innerHTML = `<div>${name}<small>${plan}<span> · Active</span></small></div>
    ${meter(hours, next, name + " five-hour allowance")}${meter(week, weeklyReset, name + " weekly allowance")}<button type="button"></button>`
  list.append(row)
  row.querySelector('button').onclick = () => {
    if (list.ariaBusy === "true") return
    if (index === active) {
      statusLine.textContent = 'In the app, this opens ChatGPT as ' + name + '.'
      return
    }
    list.ariaBusy = "true"
    statusLine.textContent = 'Reopening ChatGPT with ' + name + '…'
    setTimeout(() => {
      active = index
      update()
      list.ariaBusy = "false"
      statusLine.textContent = name + ' is active in ChatGPT and Codex.'
    }, 700)
  }
})

function update() {
  Array.from(list.children).forEach((row, i) => {
    row.classList.toggle('active', i === active)
    const button = row.querySelector('button')
    button.textContent = i === active ? 'Open' : 'Switch'
    button.setAttribute('aria-label', button.textContent + ' ' + profiles[i][0])
  })
}
update()
