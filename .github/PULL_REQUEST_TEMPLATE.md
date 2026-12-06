## 变更摘要

- 说明本次修改解决的问题或新增的能力

## 变更类型

- [ ] 漏洞修复（Bug fix）
- [ ] 功能增强（Enhancement）
- [ ] 游戏版本适配（Game version update）
- [ ] 文档与工程配置（Docs / CI）

## 自检清单

- [ ] `dotnet build src/HostResync.csproj -c Release` 通过（0 警告、0 错误）
- [ ] 未破坏 `ResyncPacket` 线协议兼容性，或已同步递增 `ProtocolVersion`
- [ ] 若改动了补丁清单、私有成员或复刻原版流程，已同步更新 `docs/DEVELOPMENT.md` 与 `VanillaCopyGuard`
- [ ] 所有文档相对链接与清单版本信息一致
