function showRun(index) {
  document.querySelector('nav a[href$=".svg"]').href = index === 0 ? "initial.svg" : "network.svg"
  document.querySelectorAll('article').forEach((view, i) => { view.hidden = i !== index })
  document.querySelectorAll('.switch button').forEach((button, i) => {
    button.setAttribute('aria-pressed', String(i === index))
  })
}
for (const view of document.querySelectorAll('article')) {
  const rows = [...view.querySelectorAll('tbody tr')]
  for (const component of view.querySelectorAll('[data-link]')) {
    component.setAttribute('tabindex', '0')
    component.setAttribute('role', 'button')
    const select = () => {
      const row = rows.find(item => item.cells[0].textContent === component.dataset.link)
      rows.forEach(item => item.classList.toggle('marked', item === row))
      row?.scrollIntoView({block: 'center', inline: 'nearest'})
    }
    component.addEventListener('click', select)
    component.addEventListener('keydown', event => {
      if (event.key === 'Enter' || event.key === ' ') {
        event.preventDefault()
        select()
      }
    })
  }
}

window.addEventListener('beforeprint', () => {
  for (const details of document.querySelectorAll('details:not([open])')) {
    details.dataset.printOpen = '1'
    details.open = true
  }
})
window.addEventListener('afterprint', () => {
  for (const details of document.querySelectorAll('details[data-print-open]')) {
    details.open = false
    delete details.dataset.printOpen
  }
})
