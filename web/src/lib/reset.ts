// Demo reset, told to every open Ekota tab: the dashboard and the phone often sit in separate windows,
// and the API has no live event for a reset. Pages listen for RESET_EVENT on window.

export const RESET_EVENT = 'ekota:reset'

const channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('ekota')
channel?.addEventListener('message', (e: MessageEvent) => {
  if (e.data === 'reset') window.dispatchEvent(new Event(RESET_EVENT))
})

/** Call after POST /api/demo/reset succeeded: clears this tab and every other open tab. */
export function announceReset() {
  window.dispatchEvent(new Event(RESET_EVENT))
  channel?.postMessage('reset')
}
