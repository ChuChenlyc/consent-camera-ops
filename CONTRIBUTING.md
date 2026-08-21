# Contributing to Consent Camera Ops

Thanks for your interest in contributing to **Consent Camera Ops**.

This project is a consent-first remote camera operations demo. Contributions should preserve the core principle: the server must not bypass local Windows user confirmation before opening a camera.

## Before You Start

- This is an experimental, internal-network/prototype project, not a production-grade monitoring system.
- Test only in a trusted network or VPN-protected environment.
- Follow local laws, organizational policies, and informed-consent requirements for any camera use.

## Proposing Changes

1. Open a pull request against the `main` branch.
2. Keep changes focused and minimal. Describe what changed and why.
3. For server changes, verify that the device token and admin token flows remain independent.
4. For client changes, verify that local consent still gates camera access and that the camera is released promptly when streaming stops or the user cancels.
5. Do not commit real tokens, real server addresses, camera data, or logs.

## Security Issues

Do **not** open public issues for security vulnerabilities.

As stated in the README, do not paste real addresses, tokens, video, or logs into public issues or discussions. Report security concerns privately instead.

## Style and Scope

- Keep documentation in Simplified Chinese where the README is in Simplified Chinese.
- Do not add production deployment secrets, default credentials, or public-network exposure guidance.
- Preserve the existing project structure unless a change is explicitly justified.

## License

By contributing, you agree that your contributions are licensed under the project's [MIT License](LICENSE).
