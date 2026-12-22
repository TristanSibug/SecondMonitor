const featureDemo = document.querySelector('[data-feature-demo]');
const sceneTemplate = document.querySelector('#feature-scene');
const motion = window.matchMedia('(prefers-reduced-motion: no-preference)');
const tabList = document.createElement('div');
tabList.className = 'demo-tabs';
tabList.setAttribute('role', 'tablist');
tabList.setAttribute('aria-label', 'Second Monitor features');

const features = Array.from(featureDemo.children, (article) => {
  const mode = article.dataset.demo;
  const tab = document.createElement('button');
  const title = document.createElement('span');
  title.textContent = article.querySelector('h3').textContent;
  tab.type = 'button';
  tab.id = `feature-tab-${mode}`;
  tab.setAttribute('role', 'tab');
  tab.append(article.querySelector('.feature-icon'), title);
  tabList.append(tab);

  const panel = document.createElement('div');
  const copy = article.querySelector('p');
  const scene = sceneTemplate.content.firstElementChild.cloneNode(true);
  panel.id = `feature-panel-${mode}`;
  tab.setAttribute('aria-controls', panel.id);
  panel.className = 'demo-panel';
  panel.setAttribute('role', 'tabpanel');
  panel.setAttribute('aria-labelledby', tab.id);
  panel.tabIndex = 0;
  copy.className = 'demo-copy';
  scene.dataset.mode = mode;
  panel.append(copy, scene);
  return { tab, panel, scene };
});

let selectedIndex = 0;
const visibleFraction = 0.65;
const observer = 'IntersectionObserver' in window
  ? new IntersectionObserver(updatePlayback, { threshold: [0, visibleFraction] })
  : null;

function updatePlayback(entries) {
  const { scene } = features[selectedIndex];
  if (document.hidden || !motion.matches) return;
  for (const entry of entries) {
    if (entry.target !== scene) continue;
    // Wait for the illustration itself, then only reset after a full exit.
    if (!entry.isIntersecting) scene.classList.remove('is-playing');
    else if (entry.intersectionRatio >= visibleFraction) scene.classList.add('is-playing');
  }
}

function preparePlayback(replay = false) {
  const { scene } = features[selectedIndex];
  observer?.disconnect();
  scene.classList.remove('is-playing');
  if (!motion.matches || document.hidden) return;
  if (observer) {
    observer.observe(scene);
  } else if (replay) {
    // Without visibility detection, only animate on an explicit tab selection.
    void scene.offsetWidth;
    scene.classList.add('is-playing');
  }
}

function selectFeature(index, replay = true) {
  selectedIndex = index;
  for (const [position, feature] of features.entries()) {
    const selected = position === index;
    feature.tab.setAttribute('aria-selected', String(selected));
    feature.tab.tabIndex = selected ? 0 : -1;
    feature.panel.hidden = !selected;
    if (!selected) feature.scene.classList.remove('is-playing');
  }
  preparePlayback(replay);
}

for (const [index, feature] of features.entries()) {
  feature.tab.addEventListener('click', () => selectFeature(index));

  feature.tab.addEventListener('keydown', (event) => {
    let nextIndex;
    switch (event.key) {
      case 'ArrowLeft': nextIndex = (index + features.length - 1) % features.length; break;
      case 'ArrowRight': nextIndex = (index + 1) % features.length; break;
      case 'Home': nextIndex = 0; break;
      case 'End': nextIndex = features.length - 1; break;
      default: return;
    }
    event.preventDefault();
    feature.tab.tabIndex = -1;
    features[nextIndex].tab.tabIndex = 0;
    features[nextIndex].tab.focus();
  });
}

tabList.addEventListener('focusout', (event) => {
  if (tabList.contains(event.relatedTarget)) return;
  for (const [index, feature] of features.entries()) {
    feature.tab.tabIndex = index === selectedIndex ? 0 : -1;
  }
});

motion.addEventListener('change', () => preparePlayback());
document.addEventListener('visibilitychange', () => preparePlayback());

featureDemo.classList.add('demo-enhanced');
if (observer) featureDemo.classList.add('demo-observed');
featureDemo.replaceChildren(tabList, ...features.map(({ panel }) => panel));
selectFeature(0, false);
