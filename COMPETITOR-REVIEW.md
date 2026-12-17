# 巡航 0.5：对标决策与验收

调研日期：2026-12-17。GitHub 星标与项目知名度只能代表一定的兴趣度，不等同于市场份额或「最好用」。这次按 20 台 Linux 内网、原生 Windows 客户端、离线部署和容易卸载来选参考。

| 对标对象 | 从官方资料核查的做法 | 这次落地 |
| --- | --- | --- |
| [Uptime Kuma](https://github.com/louislam/uptime-kuma) · [维护说明](https://github.com/louislam/uptime-kuma/wiki/Maintenance) | 专注于健康状态和可用性；维护与普通正常状态不同 | 不提供演示资产；空工作区直接给录入／批量导入入口，启用和自动调度分离。未接到的主机不能显示正常。 |
| [Zabbix 主机列表](https://www.zabbix.com/documentation/7.4/en/manual/web_interface/frontend_sections/monitoring/hosts) · [告警确认](https://www.zabbix.com/documentation/current/en/manual/events/acknowledgment) | 主机、组、可用性和最新数据分层；确认问题不会把故障标成恢复 | 将当前问题与历史分开查看，保存确认备注与审计，恢复后再次告警不会沿用上一条确认。 |
| [Checkmk 配置监控](https://docs.checkmk.com/latest/en/intro_setup_monitor.html) | 以主机和采集器接入为先，确认后再纳入监控 | 支持暂停状态录入，单独验证已知目标的连接及检查返回，不写巡检历史、不发送通知。 |
| [NSIS](https://nsis.sourceforge.io/Features) · [现代 Windows 向导](https://nsis.sourceforge.io/Docs/Modern%20UI%202/Readme.html) | 成熟的 Unicode 安装向导、有独立卸载执行流程 | 以前的自写临时卸载器替换为 NSIS 原生卸载；针对安装目录、忙状态和登记版本做校验。单独保留资产、配置、SQLite 历史。 |

## Windows 验收

- 使用独立安装目录和独立 Windows“卸载应用”测试登记，执行登记中的卸载命令，校验卸载进程和真实文件、注册表状态，而不是直接测试删除函数。
- 首开真实空工作区，定时任务默认为停止；导入暂停资产不发请求。服务器接入检查必须确认，该次检查不计入日报或告警。
- 覆盖首次安装、登记、覆盖升级、应用关闭时卸载、应用运行时拒绝卸载，以及保留现有配置和历史。不擅自卸载使用中的副本。
- 不宣称等同于 Zabbix 或 Checkmk 的完整能力：此版不包含维护日历、多用户权限、SNMP、日志和数据库插件、磁盘趋势预测、网段扫描、远程修复或自动发现。先在公司批准的两台服务器上验收，再接入剩余机器。
