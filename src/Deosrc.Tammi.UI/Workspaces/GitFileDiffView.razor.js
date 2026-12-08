import { attach as attachSplitter } from "../Components/Splitter.razor.js";

// Keeps the two panes of a conflicted file's comparison scrolled the same distance sideways. Scroll events don't bubble, so the
// body listens in the capture phase, which also covers panes that are drawn again when the diff is read again.

export function attach(body) {
  if (!body || body.dataset.scrollSync) {
    return;
  }

  body.dataset.scrollSync = 'true';

  // What each pane was last set to by this script. The scroll event that setting raises is an echo, not the user
  // scrolling, so it's ignored. Ignoring it by time instead let a late echo, carrying an older position, move the
  // pane under the cursor back, which made it judder.
  const assigned = new WeakMap();
  body.addEventListener('scroll', event => {
    const pane = event.target;
    if (!(pane instanceof HTMLElement) || !pane.classList.contains('git-diff-pane')) {
      return;
    }

    const echo = assigned.get(pane);
    if (echo !== undefined) {
      assigned.delete(pane);
      if (Math.abs(echo - pane.scrollLeft) < 1) {
        return;
      }
    }

    for (const other of pane.parentElement.children) {
      if (other !== pane && Math.abs(other.scrollLeft - pane.scrollLeft) >= 1) {
        other.scrollLeft = pane.scrollLeft;
        assigned.set(other, other.scrollLeft);
      }
    }
  }, true);
}

// Makes `bar`, the Splitter above the resulting file `panel` in the diff `root`, resize the panel: drag it up to make
// the panel taller. The panel keeps at least its title and a row, and the two sides above keep some room.
//
// The panel starts at `savedHeight`, the height the user chose in pixels (a share of the diff when it's null), and
// `dotNet.OnResultHeightChanged` is told the height the user chooses.
export function attachResultSplitter(root, panel, bar, savedHeight, dotNet) {
  // Null when the diff has left the page before this ran.
  if (!root || !panel || !bar) {
    return null;
  }

  const minimum = 80;
  const sidesMinimum = 120;

  return attachSplitter({
    bar,
    vertical: false,
    reverse: true,
    getSize: () => panel.offsetHeight,
    min: () => minimum,
    max: () => Math.max(minimum, Math.floor(root.clientHeight - sidesMinimum - bar.offsetHeight)),
    defaultSize: () => null,
    apply: (height) => {
      if (height === null) {
        panel.style.removeProperty('flex-basis');
      } else {
        panel.style.flexBasis = `${height}px`;
      }
    },
    observe: root,
    saved: savedHeight,
    save: (height) => dotNet.invokeMethodAsync('OnResultHeightChanged', height).catch(() => {
      // The diff has gone: the height is lost, which only means the panel opens at its old height next time.
    }),
  });
}
