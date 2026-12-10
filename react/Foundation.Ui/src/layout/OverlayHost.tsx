import type { NormalizedFoundationLayout } from "./layoutConfig";

export function OverlayHost({ layout }: { layout: NormalizedFoundationLayout }) {
  return (
    <>
      {layout.overlays.modalRoot ? <div id="foundation-modal-root" data-foundation-overlay-root="modal" /> : null}
      {layout.overlays.drawerRoot ? <div id="foundation-drawer-root" data-foundation-overlay-root="drawer" /> : null}
      {layout.overlays.toastRoot ? <div id="foundation-toast-root" data-foundation-overlay-root="toast" /> : null}
    </>
  );
}
