# Changelog

## [1.23.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.22.0...v1.23.0) (2026-12-14)


### New features

* size the context bar from the model and mark where auto-compaction fires ([e0c53f6](https://github.com/atc-net/atc-claude-kanban/commit/e0c53f6e2da94b941f3332848ebd794c0f738ac9))


### Bug fixes

* ignore a recorded session cost that later turns have outgrown ([0e79c7d](https://github.com/atc-net/atc-claude-kanban/commit/0e79c7dc00156cd021b459ab96292ed50bf4a89d))
* price one-hour cache writes and show Claude Code's recorded session cost ([32d1fd9](https://github.com/atc-net/atc-claude-kanban/commit/32d1fd90c121b04e48d5f03e6bd6b97e678702d1))
* show a session's latest title and rescan a trimmed transcript for task creates ([065582d](https://github.com/atc-net/atc-claude-kanban/commit/065582de37cd6338f1bc3d45b8b850f0e44fcd73))
* widen transcript tail reads and use live-session status for activity ([78b2f41](https://github.com/atc-net/atc-claude-kanban/commit/78b2f41fb7fc1322037381e866800b1b7ae813f4))

## [1.22.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.21.1...v1.22.0) (2026-12-09)


### New features

* **cli:** show the options for -h and --help ([3f432af](https://github.com/atc-net/atc-claude-kanban/commit/3f432af943ea219aab17b42c0548b5ecbba665c3))
* use the shared NuGet update check and rename ATC_NO_UPDATE_CHECK to ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK ([091a60b](https://github.com/atc-net/atc-claude-kanban/commit/091a60b74f3dc911e8ba2e0805833d995c2ee960))


### Upgrades

* **deps:** add Atc.Console.Spectre and update the Atc packages ([b696ff9](https://github.com/atc-net/atc-claude-kanban/commit/b696ff91ba3ae6c28f8b9699682a68172b0cc4d7))
* **deps:** update Atc.Console.Spectre to the newest version ([a3c940d](https://github.com/atc-net/atc-claude-kanban/commit/a3c940d6e3f8bf8e1507f25fdd0060951f7f9b28))
* **deps:** update FileProviders.Embedded and SourceLink ([116626d](https://github.com/atc-net/atc-claude-kanban/commit/116626d2a1b2c36ab4c59ddae2e466ba442ed2ff))


### Bug fixes

* **cli:** name the option in validation errors ([f2ea88d](https://github.com/atc-net/atc-claude-kanban/commit/f2ea88dfaf219db722141670e1206bd41872762d))
* **cli:** print the version for -v and --version ([8c424d6](https://github.com/atc-net/atc-claude-kanban/commit/8c424d67fdad7a8e1c7500517de2e42dd4e9dc11))
* **cli:** refuse unknown options ([4844e22](https://github.com/atc-net/atc-claude-kanban/commit/4844e225bea52261aaa5394018e9a81a76285182))

## [1.21.1](https://github.com/atc-net/atc-claude-kanban/compare/v1.21.0...v1.21.1) (2026-11-10)


### Bug fixes

* price Fable 5.2 and Mythos 5.2 at their own list prices ([d6a1a73](https://github.com/atc-net/atc-claude-kanban/commit/d6a1a73767c66923e230dd06a76cc3a90f00fe73))

## [1.21.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.20.2...v1.21.0) (2026-10-28)


### New features

* add a task timeline endpoint built from transcript status changes ([2b5d096](https://github.com/atc-net/atc-claude-kanban/commit/2b5d096794838c498e9b75fa607eb99b855b6627))
* draw timeline bars from when tasks ran, not when files changed ([ab43b79](https://github.com/atc-net/atc-claude-kanban/commit/ab43b794864cd68a42754f4be2737609fcc18829))


### Bug fixes

* stop timeline runs at the session's last activity once it has stopped ([cb934d1](https://github.com/atc-net/atc-claude-kanban/commit/cb934d1dbcc6f93609ea1bd594f6855880500ed1))

## [1.20.2](https://github.com/atc-net/atc-claude-kanban/compare/v1.20.1...v1.20.2) (2026-10-28)


### Bug fixes

* hide empty task lists that belong to no session ([f1b99db](https://github.com/atc-net/atc-claude-kanban/commit/f1b99dbfc0bc49cced115d0f6db3058ab23857ed))
* ignore stopped sessions' leftover tasks in "Active Only" ([cf1fa38](https://github.com/atc-net/atc-claude-kanban/commit/cf1fa3876a1f578e1fc3b99e06ef5bdeaee2d128))
* keep a resumed session's stale task list hidden after it ends ([83daecd](https://github.com/atc-net/atc-claude-kanban/commit/83daecd2dac21457949c727eb762bbbed30e3e36))
* show a session's current git branch, not the one it started on ([3e528a1](https://github.com/atc-net/atc-claude-kanban/commit/3e528a124715a0bb61dbc50bf64d1082592a7131))

## [1.20.1](https://github.com/atc-net/atc-claude-kanban/compare/v1.20.0...v1.20.1) (2026-10-27)


### Bug fixes

* show a resumed session's current task list ([58c0aa0](https://github.com/atc-net/atc-claude-kanban/commit/58c0aa00259d6df072388fa9cd279fb13fd602bc))

## [1.20.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.19.0...v1.20.0) (2026-10-17)


### New features

* show latest activity on the board for sessions without tasks ([d78a874](https://github.com/atc-net/atc-claude-kanban/commit/d78a874335c524432f633fdc9e1f7658784b64d9))

## [1.19.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.18.0...v1.19.0) (2026-10-12)


### New features

* colour ANSI escape sequences in tool output ([19a020a](https://github.com/atc-net/atc-claude-kanban/commit/19a020a83fe23909e30cb894e59d7253522f6f74))
* jump to any session with Shift+P ([1154d5b](https://github.com/atc-net/atc-claude-kanban/commit/1154d5b9c4ef0d93b3560a8ea70c76e86d330828))
* price every current Claude model from the published list prices ([c63f4de](https://github.com/atc-net/atc-claude-kanban/commit/c63f4de62d3dd0cfa3f1fe48baa7cd9d460596a3))
* scroll the sidebar to a session picked with Shift+P ([1d2c4af](https://github.com/atc-net/atc-claude-kanban/commit/1d2c4afcdc7fcd0f899c7cea32e95e1efa954958))


### Bug fixes

* **ci:** publish to NuGet with trusted publishing (OIDC) ([dc629e7](https://github.com/atc-net/atc-claude-kanban/commit/dc629e73a706f697289c7480c7d1a6cd63e2fba0))
* **ci:** update release-please to v5 and pin the GitHub Actions ([94d4154](https://github.com/atc-net/atc-claude-kanban/commit/94d41548e3857b9d1fcc8eb59b70ecc7ea6d1dd2))
* escape quotes so agent text cannot break out of an attribute ([48a05c2](https://github.com/atc-net/atc-claude-kanban/commit/48a05c29042da0ac1ac7ecfe7acf27ee2e6174f6))
* harden the editor and folder launch endpoints ([cf1c059](https://github.com/atc-net/atc-claude-kanban/commit/cf1c05963cdc0ab00f1e2e32bb5979ad1772631d))
* keep the last good board when a refresh fails ([d8985be](https://github.com/atc-net/atc-claude-kanban/commit/d8985be0ce1106fe31c0eb66eaac02615e00497d))
* name only the blockers a task is still waiting on ([dddfb91](https://github.com/atc-net/atc-claude-kanban/commit/dddfb913bd1e14bbef9540e17893a7d6de59e59f))
* only request a session plan when the session has one ([a0c1202](https://github.com/atc-net/atc-claude-kanban/commit/a0c12027017e61df4bc1ca1bed5bffaa594d2f0c))
* order sessions by conversation activity, not directory mtime ([8e6e453](https://github.com/atc-net/atc-claude-kanban/commit/8e6e453105758ddb84c7e8de8286662dfa2ed0c2))
* pin the browser dependencies and render diagrams in strict mode ([93aa3dc](https://github.com/atc-net/atc-claude-kanban/commit/93aa3dcb15b2609e8b7fac4bd5d203e655b8fc56))
* pulse the live dot on real activity, not on task state ([72b1cf8](https://github.com/atc-net/atc-claude-kanban/commit/72b1cf8a46d30937ae7739c40ff94c58578302d8))
* rank a word-boundary match above one buried mid-word ([6bf04e3](https://github.com/atc-net/atc-claude-kanban/commit/6bf04e31930cd6d8caf3912acb8fa7a3f9000df8))
* replace task files instead of truncating them in place ([ab168e7](https://github.com/atc-net/atc-claude-kanban/commit/ab168e750aedee00abec115b993cdd511ef7131d))
* resolve the light theme the same way everywhere ([4f9e3cf](https://github.com/atc-net/atc-claude-kanban/commit/4f9e3cfc010f0d5ed9b0e6a9f161a14d6c3aaadf))
* **scripts:** stop the demo fixture writing a byte-order mark ([1502bfe](https://github.com/atc-net/atc-claude-kanban/commit/1502bfee11c92e2ae7d348275b7355b2cb2a5e55))
* show a background agent's hand-back as its result ([4c174fc](https://github.com/atc-net/atc-claude-kanban/commit/4c174fc939afb20138c06bd5b923da4cfb1f940c))
* split Windows project paths on the board header ([f2c266d](https://github.com/atc-net/atc-claude-kanban/commit/f2c266def24f09c6ecafc409791814724fd4eca4))
* stop bookkeeping transcript entries from masking a live session ([d0dde5e](https://github.com/atc-net/atc-claude-kanban/commit/d0dde5ea3d679ff1c03ff1f970490e32b22b4b96))
* survive a browser that refuses local storage ([1c1776a](https://github.com/atc-net/atc-claude-kanban/commit/1c1776aae11bef0f6405a3d79d0eb1fdf9f1d0f8))
* take a team row's recency from the session that is talking ([f906e2a](https://github.com/atc-net/atc-claude-kanban/commit/f906e2afa7e84f9bc6c630f96fd80a58927ef011))

## [1.18.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.17.0...v1.18.0) (2026-07-27)


### Features

* add workflow scripts viewer and run view ([09854d7](https://github.com/atc-net/atc-claude-kanban/commit/09854d7aa89dbd56bad5a9f57d02256dee76ca33))
* render images the agent reads via the Read tool ([c7cd130](https://github.com/atc-net/atc-claude-kanban/commit/c7cd130fcd609992830e48213ce65dd8e74fe02e))
* render ReportFindings tool calls as ranked findings cards ([3d3086c](https://github.com/atc-net/atc-claude-kanban/commit/3d3086cc3a7962acabaf89e32161fd2c4c1e25c8))
* resolve data directory from CLAUDE_CONFIG_DIR and CLAUDE_DIR env vars ([2f87620](https://github.com/atc-net/atc-claude-kanban/commit/2f87620c4188b09c311571aa455d9f768efd1905))


### Bug Fixes

* attach per-session self-team tasks to their owning session ([4da8510](https://github.com/atc-net/atc-claude-kanban/commit/4da85101654a5c300398700ad09110ff6dd3efa6))
* count only running subagents as active ([a2f18e4](https://github.com/atc-net/atc-claude-kanban/commit/a2f18e4a1d5de666fea630825da3c55eff5b2161))
* index only base64 sources when reading tool-result images ([68760db](https://github.com/atc-net/atc-claude-kanban/commit/68760dbaf7fa167e0d67c1fad838048aad468310))
* resolve workflow subagent transcripts nested under run directories ([77ecebe](https://github.com/atc-net/atc-claude-kanban/commit/77ecebe5cf479f89df81e5f4a3b386ca6977deb8))
* treat auto-created single-member self-teams as plain sessions ([e48f0de](https://github.com/atc-net/atc-claude-kanban/commit/e48f0de2d292c9b518b4e965f4173170d11cb916))

## [1.17.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.16.0...v1.17.0) (2026-06-12)


### Features

* add color theme picker with 17 themes ([8f4e25f](https://github.com/atc-net/atc-claude-kanban/commit/8f4e25faca2dd4a068cc690b589efb492412b727))
* add Fable 5 model pricing to cost calculator ([8582add](https://github.com/atc-net/atc-claude-kanban/commit/8582add0485d7e3e50bf9981f23d02bdd465d9b5))
* make compaction entries open the summary as markdown ([8e6da2d](https://github.com/atc-net/atc-claude-kanban/commit/8e6da2db54eab8deaab4fbf70a23b6545051adc0))
* render markdown in assistant message previews with boundary-aware truncation ([6078d3e](https://github.com/atc-net/atc-claude-kanban/commit/6078d3e7121d0126b151d32241aa48e3cd9b5d3a))
* show subagent tool-count and duration in the session usage modal ([194aaf7](https://github.com/atc-net/atc-claude-kanban/commit/194aaf7d84b9c1d48dd7928fbd84b695975b12d7))
* surface task-notification result and usage in the session log ([69ac9a1](https://github.com/atc-net/atc-claude-kanban/commit/69ac9a15c4bb44cceaea648c341093ddd95c4c82))


### Bug Fixes

* align session pin button and subagent badge with sidebar icon row ([ffd6cec](https://github.com/atc-net/atc-claude-kanban/commit/ffd6cec48c6fba0fe1636f29a1d3be7868a8953a))
* move default port to 3541 ([ff1695d](https://github.com/atc-net/atc-claude-kanban/commit/ff1695dd6b7332160731ac51bdf471032af3760f))

## [1.16.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.15.1...v1.16.0) (2026-06-07)


### Features

* auto-expand active project sections ([b0f42af](https://github.com/atc-net/atc-claude-kanban/commit/b0f42af6850cb11a483d11272cce050c1f7d29bc))
* distinct CPU-chip icon for Agent tool entries ([fd03798](https://github.com/atc-net/atc-claude-kanban/commit/fd03798ad3388940c76944aee3466bc77615c904))
* render command/notification XML as structured message detail ([763a1f6](https://github.com/atc-net/atc-claude-kanban/commit/763a1f6635d3e5229885e2b359eea645c8cfab50))
* render queued messages in session log ([b249429](https://github.com/atc-net/atc-claude-kanban/commit/b2494297a8a5b681184eea72212b462631c9bb1c))
* surface session /goal in dashboard ([7824320](https://github.com/atc-net/atc-claude-kanban/commit/782432085c659e14f4d287a04f87e88901b78ac6))


### Bug Fixes

* preserve compaction summary when collapsing duplicate entries ([102e4dc](https://github.com/atc-net/atc-claude-kanban/commit/102e4dceca24500afc74e5b46aac528df4eefaa0))
* route queued messages through the user-message filter ([c533bdc](https://github.com/atc-net/atc-claude-kanban/commit/c533bdc07afad82a667e3e28c6aeada0ba53b25b))

## [1.15.1](https://github.com/atc-net/atc-claude-kanban/compare/v1.15.0...v1.15.1) (2026-05-29)


### Bug Fixes

* correct session usage cost accounting and add per-model breakdown ([a127e7a](https://github.com/atc-net/atc-claude-kanban/commit/a127e7a7e6f4050745a20c6da0f63f5c8bd4f67c))

## [1.15.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.14.0...v1.15.0) (2026-05-27)


### Features

* add per-session tool statistics modal ([19837b3](https://github.com/atc-net/atc-claude-kanban/commit/19837b39970c73ca248011fa1f1dbf8e6c0a5e29))
* add session usage and per-subagent model-stats modal ([ba6659c](https://github.com/atc-net/atc-claude-kanban/commit/ba6659cc0b0ce9b5888c9ba733a82bd531756dc2))
* capture and show AskUserQuestion answers in message detail ([7b54db3](https://github.com/atc-net/atc-claude-kanban/commit/7b54db31214bd0d9d0ca8a78b5fbee991d1e78d9))
* fall back to ai-title/agent-name for session titles ([89d1c0e](https://github.com/atc-net/atc-claude-kanban/commit/89d1c0e6b652a46cd9594b2b7ecf1666ca71872b))
* group sidebar sessions by project with active counts ([ae3b6e6](https://github.com/atc-net/atc-claude-kanban/commit/ae3b6e60047a5ccf32777d533be020ab75dcc8e5))
* pin sessions to a collapsible group at the top of the sidebar ([17d7add](https://github.com/atc-net/atc-claude-kanban/commit/17d7add8d0748bb4ee4534b3c3e51b0ecb818975))
* show full tool args in message detail modal ([e8daaad](https://github.com/atc-net/atc-claude-kanban/commit/e8daaad787c3eebd4ecff16446f8d6bbf9a09eb7))
* show per-session context-window usage bar ([e644d6a](https://github.com/atc-net/atc-claude-kanban/commit/e644d6a1efea20bbcf4651b00994a5da7d47a50c))
* show user image attachments in message panel ([d9d09a2](https://github.com/atc-net/atc-claude-kanban/commit/d9d09a27160cf75dcd5f8e0d0b5ae1fd07b73a5f))


### Bug Fixes

* drop duplicate tool name from session log entries ([8f92133](https://github.com/atc-net/atc-claude-kanban/commit/8f9213342736eaf076d601bc9da3001366aa3dfe))
* let Ctrl/Cmd/Alt shortcuts fall through to the browser ([40db946](https://github.com/atc-net/atc-claude-kanban/commit/40db946c32eb630a6f1e952e2d1feeb7ec6f4e8c))

## [1.14.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.13.0...v1.14.0) (2026-05-13)


### Features

* show scratchpad badge in sidebar for sessions with notes ([7154b9f](https://github.com/atc-net/atc-claude-kanban/commit/7154b9f09cd2affa4a0d3832ab86af00b11e5ea8))


### Bug Fixes

* scope scratchpad to the session it was opened for ([d3c214c](https://github.com/atc-net/atc-claude-kanban/commit/d3c214c3729b356afd714e456ebb763955037f7f))

## [1.13.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.12.1...v1.13.0) (2026-05-11)


### Features

* add Ctrl+D shortcut to dismiss selected session ([e5fbd17](https://github.com/atc-net/atc-claude-kanban/commit/e5fbd17641eaef611ca3885f6369183b1c33345a))
* add fullscreen toggle to message detail modal ([ec30a42](https://github.com/atc-net/atc-claude-kanban/commit/ec30a4270e8138ae1dcb2c3b0e0835654812006b))
* copy current session id with Shift+C ([c7de4f9](https://github.com/atc-net/atc-claude-kanban/commit/c7de4f9abfe0b7cfd7b808f242ca85394989b1d5))
* mark rejected and killed sub-agents as stopped ([9f9636e](https://github.com/atc-net/atc-claude-kanban/commit/9f9636e36f504386d461ed4fae4da265915ce12a))
* persist message panel open state across reloads ([c80cd50](https://github.com/atc-net/atc-claude-kanban/commit/c80cd50f8f74606114ff9825e9ebf9b8bc206973))


### Bug Fixes

* drop interrupt-only user messages and cover array-content text ([18fa3cd](https://github.com/atc-net/atc-claude-kanban/commit/18fa3cd565454e0c4eea221c4d329aaf7a163b28))
* extract inline /compact summary from session JSONL ([79d3cce](https://github.com/atc-net/atc-claude-kanban/commit/79d3cce3c557626ebc882ef2256dc4d7432cfd78))
* prevent shadow JSONL from overwriting resolved session metadata ([ab6296a](https://github.com/atc-net/atc-claude-kanban/commit/ab6296a3690606ee61544c2d7176f33bd3a225f2))

## [1.12.1](https://github.com/atc-net/atc-claude-kanban/compare/v1.12.0...v1.12.1) (2026-04-20)


### Bug Fixes

* cancel deferred session info hydration when modal is closed ([d449d06](https://github.com/atc-net/atc-claude-kanban/commit/d449d06b0f8a1ac4eb98f67daad26dc8981ef4c6))
* surface latest cwd when a session changes directory mid-run ([dcf7bd8](https://github.com/atc-net/atc-claude-kanban/commit/dcf7bd8d7d7b4a7889c0a4a01eec32b680f12fd3))


### Performance Improvements

* open session info modal instantly and hydrate in background ([405d23e](https://github.com/atc-net/atc-claude-kanban/commit/405d23e091addc8793187c64850961fb4a1b0d70))

## [1.12.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.11.0...v1.12.0) (2026-04-12)


### Features

* add R keyboard shortcut for soft data refresh ([5167a5f](https://github.com/atc-net/atc-claude-kanban/commit/5167a5fbe338e7cd0f308b6b4d8488be3abef8d3))
* add toast type variants with success, error, and info styling ([f248b5a](https://github.com/atc-net/atc-claude-kanban/commit/f248b5aa908202e751f2b075344f5fae8c521d24))
* improve help modal with two-column layout and wider width ([d028a6f](https://github.com/atc-net/atc-claude-kanban/commit/d028a6f42fec4502d3e5e5b66f5f9e12540d276d))
* keep current session visible in sidebar when active filter is on ([9969385](https://github.com/atc-net/atc-claude-kanban/commit/996938548d52a8e8147d0802c76e3aa752f29163))

## [1.11.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.10.0...v1.11.0) (2026-04-06)


### Features

* add A shortcut for all-tasks view and indicate estimated cost ([28b9d9b](https://github.com/atc-net/atc-claude-kanban/commit/28b9d9b7317385ef7eb0adef3fc37957e60be995))
* add T keyboard shortcut for theme toggle ([0a18bba](https://github.com/atc-net/atc-claude-kanban/commit/0a18bba38cb16abdae734e80d8f304cd131c3bed))
* add wrap-around session navigation ([c182753](https://github.com/atc-net/atc-claude-kanban/commit/c182753ecc314e4996ce4a7b258d36af2fd6f867))


### Bug Fixes

* close modal and deselect session on dismiss ([75856e0](https://github.com/atc-net/atc-claude-kanban/commit/75856e0c80a125eec00411ee7e9e01abe8835f34))

## [1.10.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.9.2...v1.10.0) (2026-04-03)


### Features

* add CWD field to session info modal ([b791c88](https://github.com/atc-net/atc-claude-kanban/commit/b791c8880e909ed864a35e5d7624595f28134a22))
* add dismiss button to session info modal ([ca25cde](https://github.com/atc-net/atc-claude-kanban/commit/ca25cde46ebd550e3f6899a3c03fe16b68133dd2))
* show agent description in subagent cards with copy button ([4a939ef](https://github.com/atc-net/atc-claude-kanban/commit/4a939ef4953b0f516d8aa1bfbfeb5e7094f106b7))
* show Read tool offset/limit inline in message panel ([0ad4d7f](https://github.com/atc-net/atc-claude-kanban/commit/0ad4d7fee7b8b8786a659352eeb6d0c8c692084c))


### Performance Improvements

* skip task fetch on metadata events and poll on hidden tab ([65deb62](https://github.com/atc-net/atc-claude-kanban/commit/65deb62955b5dad8fb320dcc419f94ff6072f70c))

## [1.9.2](https://github.com/atc-net/atc-claude-kanban/compare/v1.9.1...v1.9.2) (2026-03-27)


### Bug Fixes

* preserve subagent panel collapsed state across SSE updates ([66a8f3d](https://github.com/atc-net/atc-claude-kanban/commit/66a8f3d4f615b9ff3e679b8d458cc9dab279325e))

## [1.9.1](https://github.com/atc-net/atc-claude-kanban/compare/v1.9.0...v1.9.1) (2026-03-24)


### Bug Fixes

* enrich non-task sessions with activity status and token usage ([560cdb5](https://github.com/atc-net/atc-claude-kanban/commit/560cdb5d14fdba523ae8a765034485e1f649fa70))
* improve active filter and token cost thresholds ([66e6a9d](https://github.com/atc-net/atc-claude-kanban/commit/66e6a9dab91b862b8d91385eef4a2b86564d5662))

## [1.9.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.8.0...v1.9.0) (2026-03-24)


### Features

* add mermaid.js diagram rendering in plan modals ([572e1d4](https://github.com/atc-net/atc-claude-kanban/commit/572e1d4fbac40ce6cbc462a906f75ad768d311ea))
* add message pagination with infinite scroll ([ebc4408](https://github.com/atc-net/atc-claude-kanban/commit/ebc4408b69cd85bf7cdddf6a0cf2eb920efc2200))
* add system message filtering and compaction labels ([399f25a](https://github.com/atc-net/atc-claude-kanban/commit/399f25aa42dbbbbf7ce4cf733a8f6820e564b186))
* add tool-specific icons and consecutive tool grouping ([c6ca882](https://github.com/atc-net/atc-claude-kanban/commit/c6ca8829bf4d2a79ec43546f7126f26dda467775))
* extract and display agent names from JSONL ([ef2b4f2](https://github.com/atc-net/atc-claude-kanban/commit/ef2b4f25bd0e5e594d74144f7353ecbc17404e38))


### Bug Fixes

* discover sessions from JSONL files without task directories ([ccabe49](https://github.com/atc-net/atc-claude-kanban/commit/ccabe4917a429344d2fff84bb24e6804b9667156))
* fuzzy search backslash paths, scroll overflow, modal sizing, cache keys ([a353184](https://github.com/atc-net/atc-claude-kanban/commit/a3531846afdd8507cddf89ed2cadc63ddaed5067))

## [1.8.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.7.0...v1.8.0) (2026-03-21)


### Features

* add drag-drop, scratchpad, resizable panels, and open-in-editor ([151339f](https://github.com/atc-net/atc-claude-kanban/commit/151339f9abc38ac44cc75ee4cfffafd6361691cd))
* add session activity status and token/cost tracking ([4daa58b](https://github.com/atc-net/atc-claude-kanban/commit/4daa58bc2caf58cffa57c15e2e9171a3675b5222))
* add session message log panel with JSONL transcript parsing ([50affe2](https://github.com/atc-net/atc-claude-kanban/commit/50affe2d460af2f7fcbc7a26999296936c63ab09))


### Bug Fixes

* wire subagent log viewer to match agents by description ([b6c7206](https://github.com/atc-net/atc-claude-kanban/commit/b6c72063aaaabeca167899b5f2962b1c7082fd06))


### Performance Improvements

* add JSON pre-filter guard to reduce first-chance exceptions ([58286c6](https://github.com/atc-net/atc-claude-kanban/commit/58286c6fe0f1177fb0db6ca5abd4d88ffda26263))

## [1.7.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.6.0...v1.7.0) (2026-03-03)


### Features

* add 3-state subagent lifecycle, last-message capture, and adaptive polling ([9ee080b](https://github.com/atc-net/atc-claude-kanban/commit/9ee080b57fb54a2cbf935f8963eb91e9c7b19cf5))

## [1.6.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.5.0...v1.6.0) (2026-03-02)


### Features

* add copy-to-clipboard button on subagent cards ([166d05c](https://github.com/atc-net/atc-claude-kanban/commit/166d05c0498fb5295ec7f2514f726b72e6cdf05a))
* expose transcript path and add open-folder button for subagents ([7a9b5a5](https://github.com/atc-net/atc-claude-kanban/commit/7a9b5a5360d490b9f967962049eb3ac9b779b788))
* sort sessions by task activity in filtered views ([913a0c4](https://github.com/atc-net/atc-claude-kanban/commit/913a0c459cd162b77118819342bc1cae334d7a47))


### Bug Fixes

* preserve scroll position on SSE-triggered re-renders ([0bcdf98](https://github.com/atc-net/atc-claude-kanban/commit/0bcdf98e7d0f71c61d569626f975c0ddef3fad20))

## [1.5.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.4.0...v1.5.0) (2026-02-25)


### Features

* add background auto-update check via NuGet on startup ([161c39e](https://github.com/atc-net/atc-claude-kanban/commit/161c39ed7062980c80e104abde5b3ff3ced44322))

## [1.4.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.3.0...v1.4.0) (2026-02-24)


### Features

* add gradient coloring to Claude Kanban label and use braille characters ([54b0a32](https://github.com/atc-net/atc-claude-kanban/commit/54b0a32742cb89d63a3bf3e6d97be6acc02b0fd5))
* add styled watcher registration output to console ([fe317fe](https://github.com/atc-net/atc-claude-kanban/commit/fe317fe17b240a9865b0679044dd1ca9ae9b8aed))


### Bug Fixes

* set console output encoding to UTF-8 for dotnet tool emoji rendering ([fd8e48e](https://github.com/atc-net/atc-claude-kanban/commit/fd8e48e7e1e833473e258f1396992b5ff6c7811b))

## [1.3.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.2.1...v1.3.0) (2026-02-24)


### Features

* add colored ASCII art startup banner ([ddae574](https://github.com/atc-net/atc-claude-kanban/commit/ddae5747c0793ec69f02aa17dacc1c2b61c7a7d5))

## [1.2.1](https://github.com/atc-net/atc-claude-kanban/compare/v1.2.0...v1.2.1) (2026-02-23)


### Bug Fixes

* apply project filter to completed sessions instead of showing all ([855f0d3](https://github.com/atc-net/atc-claude-kanban/commit/855f0d36aee2123278c45e113d50dc7ee3073f82))

## [1.2.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.1.3...v1.2.0) (2026-02-21)


### Features

* add loading state to addNote mutation ([a5c7337](https://github.com/atc-net/atc-claude-kanban/commit/a5c733713e71a091ae82f3798eea12461f4457c3))
* add loading state to confirmDelete and replace alert() with toast ([dcc0c83](https://github.com/atc-net/atc-claude-kanban/commit/dcc0c83fbeccd7b2fd36e45cf6ebaea9ae415094))
* add loading state to saveTaskField mutation ([84c7117](https://github.com/atc-net/atc-claude-kanban/commit/84c7117033961e933e077d68396347694e7abda8))
* add loading state with progress to bulk delete session tasks ([0ee8db0](https://github.com/atc-net/atc-claude-kanban/commit/0ee8db0cf23a82a319c0bdbdb78de9e45d0e9b98))
* add reusable showToast helper and disabled button styles ([9155621](https://github.com/atc-net/atc-claude-kanban/commit/9155621b8439a6878772a71d327b3136f62e634b))
* show more of the subagent description when card is expanded ([17e3920](https://github.com/atc-net/atc-claude-kanban/commit/17e392092045e6524c5279dc00b51f3734178d0f))


### Bug Fixes

* always refresh current session data on any SSE event ([8bf7385](https://github.com/atc-net/atc-claude-kanban/commit/8bf7385cc1cf9ba718f0b7dbbec901a70f5cadcc))
* prevent modal content clicks from closing the dialog ([dfc24e4](https://github.com/atc-net/atc-claude-kanban/commit/dfc24e449899f429231cb63d9d783c013cc4a55b))
* remove 100-character truncation from subagent descriptions ([729290e](https://github.com/atc-net/atc-claude-kanban/commit/729290e70f9526ed9c1c2d947a0bfd46dfade209))

## [1.1.3](https://github.com/atc-net/atc-claude-kanban/compare/v1.1.2...v1.1.3) (2026-02-20)


### Bug Fixes

* clean teammate-message tags from subagent descriptions on backend before truncation ([558dccc](https://github.com/atc-net/atc-claude-kanban/commit/558dcccb0dda2cc4443901e53d2d94b02115d0ed))
* preserve session progress when task files are removed but directory remains ([9b8ce06](https://github.com/atc-net/atc-claude-kanban/commit/9b8ce06fb39f9b7b4fa7ac397c66415df2656875))
* replace reset filter reload icon with X-circle and add loading spinner ([93d1140](https://github.com/atc-net/atc-claude-kanban/commit/93d114082dd08ddee864e17a08eb70edcceb7af4))
* use monospace font for headers and logo to match content style ([b5f0995](https://github.com/atc-net/atc-claude-kanban/commit/b5f0995fbc5a8f3099672920c7ff20893d41af27))

## [1.1.2](https://github.com/atc-net/atc-claude-kanban/compare/v1.1.1...v1.1.2) (2026-02-20)


### Bug Fixes

* preserve expanded subagent card state across SSE re-renders ([7422aa7](https://github.com/atc-net/atc-claude-kanban/commit/7422aa7db55eaa2ab6da6f2447bb9c25132d54f9))

## [1.1.1](https://github.com/atc-net/atc-claude-kanban/compare/v1.1.0...v1.1.1) (2026-02-18)


### Bug Fixes

* Added .kanban:has(.owner-filter-bar.visible) { padding-top: 60px; } so the column headers are pushed down when the "All Members" dropdown is visible ([226209e](https://github.com/atc-net/atc-claude-kanban/commit/226209e97e74e3a36d7415af7fb8af33915c5167))
* auto-select session when project filter matches exactly one ([17581a8](https://github.com/atc-net/atc-claude-kanban/commit/17581a8b12fc9b9af55c8373d60920bc972216b4))
* inherit project and branch from lead session for team sessions ([fc9dd68](https://github.com/atc-net/atc-claude-kanban/commit/fc9dd68c674eb4739aa743ddd0bf2d25040ef007))
* invalidate subagent cache on metadata-update SSE events ([aa95015](https://github.com/atc-net/atc-claude-kanban/commit/aa95015e28db8cbed2484afcc1bb911a727ae5b5))
* merge team lead sessions so subagents appear on the team row ([828c3ba](https://github.com/atc-net/atc-claude-kanban/commit/828c3ba96687050210dc6f779bc45f279489e673))
* remove dead TeamName property from TeamConfig ([c91173c](https://github.com/atc-net/atc-claude-kanban/commit/c91173c2f15f0571535ddca72295c7c103ef254e))
* TeamConfig JSON property names use camelCase to match Claude Code ([bcc013e](https://github.com/atc-net/atc-claude-kanban/commit/bcc013e572c43bfcd0acf2c26b80d91e87636c9f))

## [1.1.0](https://github.com/atc-net/atc-claude-kanban/compare/v1.0.0...v1.1.0) (2026-02-18)


### Features

* add auto-archive for stale sessions ([88e8aa7](https://github.com/atc-net/atc-claude-kanban/commit/88e8aa7e46eefd57b7180e5f09fbdcb6585e412a))
* add desktop and sound notifications on task completion ([5c2465a](https://github.com/atc-net/atc-claude-kanban/commit/5c2465af3634098637bfc4aff5a9253dc079a5e0))
* add kanban dashboard for Claude Code task sessions ([2e78372](https://github.com/atc-net/atc-claude-kanban/commit/2e783729f54d022ec193732f61a5b1d362b9933e))
* add session timeline view with task duration bars ([754d9ce](https://github.com/atc-net/atc-claude-kanban/commit/754d9cec94f2dc59e2a6323c8475ab4ecf0ee246))
* auto-find available port when default is taken ([83177ee](https://github.com/atc-net/atc-claude-kanban/commit/83177ee7b34095051e41cebdffa9fe6a40818282))


### Bug Fixes

* clear BLOCKED badge when blocking task completes ([2a3cc91](https://github.com/atc-net/atc-claude-kanban/commit/2a3cc91a3ce789d641b374f3dd86d599f36e9cff))
* exclude stale sessions from Active Only filter ([e00004e](https://github.com/atc-net/atc-claude-kanban/commit/e00004ea52214670ebde3aea04e97fc71b3a8ccf))
* make entire timeline row clickable and hoverable ([c0e1619](https://github.com/atc-net/atc-claude-kanban/commit/c0e16199358d118fc046260f32d457ab535b7a67))
