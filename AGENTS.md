# 书魂开发参考

开始地图、关系图、知识库或 AI 接入等新模块前，先查与当前任务直接相关的 GitHub 项目。优先阅读官方 README、贴近需求的示例、源码和测试。把可借鉴的设计、需要适配的差异和验收点写入对应的 DSH 任务单，评审时用任务单核对实现。

| 模块 | GitHub 参考 | 在书魂中的应用 |
|---|---|---|
| 写作与设定 | [novelWriter](https://github.com/saga-soft/novelWriter) | 参考章文组织、备注和交叉引用的使用方式。验收从条目跳到章节、返回资料卡、切换小说后的隔离。 |
| 地图 | [Tiled](https://github.com/mapeditor/tiled) · [自定义属性](https://github.com/mapeditor/tiled/blob/master/docs/manual/custom-properties.rst) | 参考地形层、对象层和自定义字段。先做可编辑地图标记，并通过资料 ID 连接当前书的卡片。 |
| 关系图 | [Nodify](https://github.com/miroiu/nodify) | WPF 节点编辑器候选。先验证拖动、连线、缩放、键盘操作，以及切换小说后的状态。业务数据保存在每本书的知识库中。 |
| 本地 AI | [Ollama](https://github.com/ollama/ollama) · [兼容接口说明](https://github.com/ollama/ollama/blob/main/docs/api/openai-compatibility.mdx) | 参考本地服务的接口和流式返回。验证模型能力、取消、失败提示及按书选取上下文。 |

引入代码或依赖前，核对拟用版本的许可证、资源授权、维护情况、发布与分发要求，以及 .NET 10/WPF 兼容性。记录仓库、版本或提交、采用范围及验证结果。novelWriter 和 Tiled 先参考工作流与数据结构。需要引入图控件时，用最小 WPF 示例验证后再决定。

参考工作使用虚构测试书与示例数据。地图、关系图和 AI 都以书魂自己的交互及数据约束为准。
