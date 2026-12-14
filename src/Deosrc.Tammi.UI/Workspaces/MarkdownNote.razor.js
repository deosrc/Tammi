// The browser side of the MarkdownNote component: hands clicked links to .NET rather than following them.

/**
 * Takes over the links in an element.
 * @param {HTMLElement} element The element holding the note.
 * @param {DotNet.DotNetObject} dotNet The component, which receives OpenLink.
 */
export function attach(element, dotNet) {
  const onClick = (event) => {
    const link = event.target.closest('a[href]');
    if (!link) {
      return;
    }

    event.preventDefault();
    // A click or a middle click, not a right click.
    if (event.button < 2) {
      dotNet.invokeMethodAsync('OpenLink', link.href);
    }
  };

  element?.addEventListener('click', onClick);
  element?.addEventListener('auxclick', onClick);
  return {
    dispose() {
      element?.removeEventListener('click', onClick);
      element?.removeEventListener('auxclick', onClick);
    },
  };
}
