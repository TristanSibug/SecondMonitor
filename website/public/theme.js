(() => {
  const canSwitch = CSS.supports('color', 'light-dark(black, white)');

  const key = 'secondmonitor-theme';
  const scheme = document.querySelector('meta[name="color-scheme"]');
  const chromeColor = document.querySelector('meta[name="theme-color"]');
  const systemDark = matchMedia('(prefers-color-scheme: dark)');
  const motion = matchMedia('(prefers-reduced-motion: no-preference)');
  let control;
  let preference;
  let followTheme;

  function applyTheme(value) {
    preference = value === 'dark' || value === 'light' ? value : null;
    scheme.content = preference || 'light dark';
    const dark = preference ? preference === 'dark' : systemDark.matches;
    chromeColor.content = dark ? '#121e19' : '#f5f6ef';

    followTheme?.(dark);
    if (control) {
      control.setAttribute('aria-pressed', String(dark));
      control.title = dark ? 'Switch to light theme' : 'Switch to dark theme';
    }
  }

  function toggleTheme() {
    const dark = preference ? preference === 'dark' : systemDark.matches;
    const next = dark === systemDark.matches ? (dark ? 'light' : 'dark') : null;
    applyTheme(next);
    try {
      if (next) localStorage.setItem(key, next);
      else localStorage.removeItem(key);
    } catch {
      // Keep the current page usable if browser storage is blocked.
    }
  }

  if (canSwitch) {
    try {
      applyTheme(localStorage.getItem(key));
    } catch {
      applyTheme(null);
    }
  }

  document.addEventListener('DOMContentLoaded', () => {
    const options = document.querySelector('.preview-options');
    if (options) {
      const link = document.querySelector('.preview-link');
      const image = link.querySelector('img');
      const buttons = options.querySelectorAll('button');
      function select(button) {
        for (const item of buttons) item.setAttribute('aria-pressed', String(item === button));
        const src = `assets/${button.dataset.image}.png`;
        link.href = src;
        image.src = src;
        image.alt = button.dataset.alt;
      }
      // Follow the page theme until the visitor picks a specific screenshot.
      followTheme = dark => select(buttons[dark ? 1 : 0]);
      for (const button of buttons) {
        button.addEventListener('click', () => {
          followTheme = null;
          select(button);
        });
      }
      if (!canSwitch) followTheme(false);
      options.hidden = false;
    }

    if (!canSwitch) return;
    control = document.querySelector('.theme-toggle');
    applyTheme(preference);
    control.hidden = false;

    control.addEventListener('click', () => {
      if (motion.matches && document.startViewTransition) {
        document.startViewTransition(toggleTheme);
      } else {
        toggleTheme();
      }
    });
  });

  if (!canSwitch) return;
  systemDark.addEventListener('change', () => applyTheme(preference));
  window.addEventListener('storage', (event) => {
    if (event.key === key || event.key === null) applyTheme(event.newValue);
  });
})();
