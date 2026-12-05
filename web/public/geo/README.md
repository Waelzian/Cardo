# 地图与地理数据

- `china.json`：中国省级行政区划边界，来自 [DataV GeoAtlas](https://geo.datav.aliyun.com/areas_v3/bound/100000_full.json)。
- `world.json`：世界国家边界，来自 [Natural Earth](https://www.naturalearthdata.com/) 110m admin-0（公有领域）。
- 省市中心点由 `tools/build-china-geo.ps1` 生成到后端嵌入资源，运行时不再下载。

DataV 边界用于本地演示与内部平台；上线前请按组织的数据合规要求确认边界数据的授权来源。
