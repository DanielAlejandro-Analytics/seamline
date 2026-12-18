## What changed

<!-- Briefly describe what this PR changes and why. -->

## How it was tested

- Windows version:
- Monitor layout (resolutions / scaling):
- GPU (if touching AI enhance):

## Checklist

- [ ] `cargo test --release --locked` and `cargo test --release --locked --manifest-path desktop/Cargo.toml` pass (if Rust code changed)
- [ ] `cargo clippy --release --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings` passes (if Rust code changed)
- [ ] All languages in `ui/lang.js` are updated (if any UI text changed)
- [ ] Verified locally without external network calls or non-commercial assets
- [ ] Contributions are licensed under GNU GPL v3
