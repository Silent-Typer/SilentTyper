# SilentTyper 3.2.2 verification

- 106 offline tests passed on Apple Silicon. One additional live test read the public GitHub README and confirmed the 3.2.1 Mac ZIP was reachable without signing in.
- A simulated newer release exercised the update prompt. Tests verified decline, explicit approval, repeated clicks, failures and a subsequent offer. The browser action was simulated. No update was installed.
- The UI smoke test rendered the offer, clicked Not now and checked 964 speed and style layouts.
- The Apple Silicon ZIP passed payload and signature checks. An extracted copy launched with isolated settings and ran for five seconds without Accessibility permission.

This local Mac build is ad-hoc signed and unnotarized. Windows source is included. No new Windows package was tested or built.

Mac ZIP SHA-256 `8ac2157c3b61a2592739bb5dbfd1e4564011c7c380fec5ffb4cd95941d142908`
