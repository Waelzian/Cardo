-- 首次初始化（数据卷为空时由 postgres 镜像执行）：IdP 使用独立数据库。
CREATE DATABASE cardo_idp OWNER cardo;
