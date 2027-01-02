# draw.io's license

The Selfhosted package bundles draw.io under the Apache License 2.0. If draw.io changes or removes its `LICENSE` file, the project stops following it until someone checks in. The last release under the Apache license stays free to use and pass on.

`external/drawio` comes from a fork, [auroris/drawio](https://github.com/auroris/drawio). Each Sunday the **draw.io fork** workflow compares draw.io's `LICENSE` with the accepted copy, `external/drawio-LICENSE`. If they match, it updates the fork. If not, it opens an issue. CI and the **Release** workflow make the same comparison.

- **To stay on the free version:** change nothing, and leave the issue open. draw.io's later security fixes do not arrive.
- **To accept the new license:** press **Sync fork** in the fork. Then, in one commit, move `external/drawio` to the new release and copy its `LICENSE` over `external/drawio-LICENSE`.

The workflow writes to the fork with a deploy key, kept in the secret `DRAWIO_FORK_KEY`. Leave Actions off in the fork.
