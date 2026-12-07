## Summary
<!-- Describe what this PR changes and why. -->

## Verification
- [ ] `dotnet build OpenNotch.sln -c Release` succeeds with 0 errors
- [ ] `dotnet test OpenNotch.sln -c Release` passes all unit, integration, and architecture tests
- [ ] `scripts/audit-privacy.ps1` passes all privacy & security checks

## Open Notch Compliance Checklist
- [ ] **Clean-Room & Licensing:** 100% original work compatible with `MPL-2.0` (core) / `Apache-2.0` (`OpenNotch.PluginSdk`)
- [ ] **DCO 1.1:** Commits are signed off (`git commit -s`)
- [ ] **Offline-by-Default:** Zero outbound network calls on clean start; any new network capability goes through `INetworkPolicyGateway`
- [ ] **Least Privilege & Architecture:** Runs `asInvoker`, zero `WH_KEYBOARD_LL`, zero P/Invoke outside `OpenNotch.Windows`
