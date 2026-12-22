using SqlSugar;
using System.Reflection;
using System.Configuration;
using MPS.Common.AuthService.Model;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using MPS.Common.Models;
using System.Security.Cryptography;
using System.Text;
using NLog;

namespace MPS.Common
{
    public class DbContext
    {
        private static SqlSugarScope _instance;
        private static SqlSugarScope _configInstance;
        private static readonly object _initLock = new object();
        private static bool _initialized = false;
        /// <summary>共享库初始化中：此期间 GetConfigDb 直接返回共享库，避免 InitDatabase → GetConfigDb 递归</summary>
        private static bool _sharedIniting = false;

        public static readonly object locker = new object();

        private static readonly Logger _runLogger = LogManager.GetLogger("runLogger");
        private static readonly Logger _mesLogger = LogManager.GetLogger("mesLogger");
        private static readonly Logger _errorLogger = LogManager.GetLogger("errorLogger");


        /// <summary>
        /// 根据 app.config 中 DbType 构造一个 SqlSugarScope（与建表/连接池无关的纯配置）。
        /// </summary>
        private static SqlSugarScope BuildScope(string connStr)
        {
            return new SqlSugarScope(new ConnectionConfig()
            {
                DbType = ResolveDbType(ConfigurationManager.AppSettings["DbType"]),
                ConnectionString = connStr,
                IsAutoCloseConnection = true,
                InitKeyType = InitKeyType.Attribute,
                MoreSettings = new ConnMoreSettings()
                {
                    IsAutoRemoveDataCache = true
                },
                AopEvents = new AopEvents
                {
                    OnError = (ex) =>
                    {
                    }
                },
                ConfigureExternalServices = new ConfigureExternalServices
                {
                    EntityNameService = (type, entity) =>
                    {
                        entity.IsDisabledDelete = true;
                        entity.IsDisabledUpdateAll = true;
                    }
                }
            });
        }

        /// <summary>
        /// 解析本地配置库连接字符串：只从 App.config 的 LocalDbConnectStr 读取，
        /// 库名固定 LocalConfig，HOST 固定 127.0.0.1（各工位连本机库，彻底隔离）。
        /// 返回 null 表示未配置，此时配置类表与生产数据同库（单库兼容模式）。
        /// </summary>
        public static string ResolveLocalConnStr()
        {
            string fromConfig = ConfigurationManager.AppSettings["LocalDbConnectStr"];
            return string.IsNullOrWhiteSpace(fromConfig) ? null : fromConfig.Trim();
        }

        /// <summary>
        /// 获取本地配置库实例。存放配置类与鉴权类表（TagDefinition / MesTagConfig / Menu /
        /// User / Role / RoleMenu / RoleManage / UserRole / MHRUser）。
        /// 未配置独立库时直接返回共享库实例，行为与单库模式完全一致。
        /// </summary>
        public static SqlSugarScope GetConfigDb()
        {
            // 共享库初始化过程中（InitDatabase 内）直接复用共享库，避免递归建表
            if (_sharedIniting)
                return _instance;

            // 独立库未配置：与生产数据同库，等同单库模式
            string localConnStr = ResolveLocalConnStr();
            if (string.IsNullOrWhiteSpace(localConnStr))
                return GetInstance();

            if (_configInstance != null)
                return _configInstance;

            lock (_initLock)
            {
                if (_configInstance != null)
                    return _configInstance;

                try
                {
                    var scope = BuildScope(localConnStr);
                    scope.DbMaintenance.CreateDatabase();
                    scope.CodeFirst.InitTables<User>();
                    scope.CodeFirst.InitTables<Role>();
                    scope.CodeFirst.InitTables<Menu>();
                    scope.CodeFirst.InitTables<RoleMenu>();
                    scope.CodeFirst.InitTables<UserRole>();
                    scope.CodeFirst.InitTables<RoleManage>();
                    scope.CodeFirst.InitTables<MHRUser>();
                    scope.CodeFirst.InitTables<MPS.Common.AuthService.Model.MesTagConfig>();
                    scope.CodeFirst.InitTables<MPS.Common.AuthService.Model.TagDefEntity>();
                    scope.CodeFirst.InitTables<MPS.Common.Models.MaterialInfo>();
                    _configInstance = scope;
                    return _configInstance;
                }
                catch (Exception ex)
                {
                    throw new Exception("初始化本地配置库失败（请检查 LocalDbConnectStr）", ex);
                }
            }
        }

        /// <summary>本地配置库是否已配置为独立库（false 表示单库模式）。</summary>
        public static bool HasSeparateConfigDb
        {
            get
            {
                try { return !string.IsNullOrWhiteSpace(ResolveLocalConnStr()); }
                catch { return false; }
            }
        }

        public static SqlSugarScope GetInstance()
        {
            if (_instance != null && _initialized)
            {
                return _instance;
            }

            lock (_initLock)
            {
                if (_instance != null && _initialized)
                {
                    return _instance;
                }

                try
                {
                    string connStr = ConfigurationManager.AppSettings["SqlConnectStr"];
                    if (string.IsNullOrEmpty(connStr))
                    {
                        throw new ConfigurationErrorsException("未找到数据库连接字符串配置");
                    }
                    _instance = BuildScope(connStr);
                    _sharedIniting = true;
                    try
                    {
                        InitDatabase();
                    }
                    finally
                    {
                        _sharedIniting = false;
                    }
                    _initialized = true;
                    // 共享库就绪后再预建本地配置库（连接串写错能在启动阶段暴露）
                    EnsureConfigDbReady();
                    return _instance;
                }
                catch (Exception ex)
                {
                    throw new Exception("初始化数据库连接失败", ex);
                }
            }
        }

        /// <summary>
        /// 根据配置解析数据库类型（app.config 中 DbType：PostgreSQL/MySql/SqlServer）。
        /// 只支持这三种：lib 目录内随包提供 Npgsql(PostgreSQL) 与 MySql.Data(MySQL) 驱动，
        /// SQL Server 使用框架内置 System.Data.SqlClient，无需额外 dll。
        /// SQLite / Oracle 未随包分发驱动，配置后会在运行时因找不到驱动而失败，故不再解析。
        /// </summary>
        private static SqlSugar.DbType ResolveDbType(string dbType)
        {
            if (string.IsNullOrWhiteSpace(dbType)) return SqlSugar.DbType.PostgreSQL;
            switch (dbType.Trim().ToLower())
            {
                case "mysql": return SqlSugar.DbType.MySql;
                case "sqlserver": return SqlSugar.DbType.SqlServer;
                case "postgresql":
                case "pgsql":
                default: return SqlSugar.DbType.PostgreSQL;
            }
        }

        private static void InitDatabase()
        {
            try
            {
                _instance.DbMaintenance.CreateDatabase();

                // 配置类与鉴权类表：独立配置库已启用时在 GetConfigDb() 里创建，
                // 共享库里不再建这些表，避免出现「共享库有表但没人写」的困惑。
                bool separate = HasSeparateConfigDb;
                if (!separate)
                {
                    _instance.CodeFirst.InitTables<User>();
                    _instance.CodeFirst.InitTables<Role>();
                    _instance.CodeFirst.InitTables<Menu>();
                    _instance.CodeFirst.InitTables<RoleMenu>();
                    _instance.CodeFirst.InitTables<UserRole>();
                    _instance.CodeFirst.InitTables<RoleManage>();
                    _instance.CodeFirst.InitTables<MHRUser>();
                    _instance.CodeFirst.InitTables<MPS.Common.AuthService.Model.MesTagConfig>();
                    _instance.CodeFirst.InitTables<MPS.Common.AuthService.Model.TagDefEntity>();
                    _instance.CodeFirst.InitTables<MPS.Common.Models.MaterialInfo>();
                    EnsureMaterialInfoSchema(_instance);
                }

                // 生产数据表：始终在共享库
                _instance.CodeFirst.InitTables<UserOperationLog>();
                EnsureUserOperationLogSchema(_instance);
                _instance.CodeFirst.InitTables<UploadData>();
                _instance.CodeFirst.As<UploadData>("LocalData").InitTables<UploadData>();
                EnsureUploadDataSchema(_instance);
                _instance.CodeFirst.InitTables<MPS.Common.Models.MaintenanceLock>();
                // 加热过程采样 / 加热出站汇总 / 校验条码（单行表）
                _instance.CodeFirst.InitTables<MPS.Common.Models.CurveProcessRecord>();
                _instance.CodeFirst.InitTables<MPS.Common.Models.CheckBarcode>();
                EnsureDefaultCheckBarcode(_instance);
                // 初始化维护任务锁行（ExpiresAt 为过去时间，任何节点可立即抢到）
                MPS.Common.MaintenanceCoordinator.EnsureLockRows(_instance);
            }
            catch (Exception ex)
            {
                throw new Exception("初始化数据库表失败", ex);
            }
        }

        /// <summary>
        /// 校验条码是单行配置表：程序启动时若表为空，插入一条测试条码，
        /// 保证页面首次打开就有数据可编辑（用户删改后不再自动补回）。
        /// </summary>
        private static void EnsureDefaultCheckBarcode(SqlSugar.SqlSugarScope db)
        {
            if (db.Queryable<MPS.Common.Models.CheckBarcode>().Any()) return;
            db.Insertable(new MPS.Common.Models.CheckBarcode
            {
                Barcode = DefaultCheckBarcode,
                UpdateTime = DateTime.Now
            }).AS("CheckBarcode").ExecuteCommand();
        }

        /// <summary>默认测试条码（24 位）。</summary>
        public const string DefaultCheckBarcode = "TEST12345678900987654321";

        /// <summary>
        /// 启动时预建本地配置库并做一次连通性检查，让连接串写错在启动阶段就暴露。
        /// 未配置独立配置库（单库模式）时为空操作。
        /// </summary>
        public static void EnsureConfigDbReady()
        {
            if (!HasSeparateConfigDb) return;
            try
            {
                GetConfigDb();
            }
            catch (Exception ex)
            {
                Error("System", "初始化本地配置库失败: " + ex.Message, 9999, "System");
                throw;
            }
        }

        /// <summary>
        /// 将 UploadData / LocalData 表迁移为新结构（幂等，与数据库类型无关）：
        ///  - UploadDataValue 列的 JSON 类型由 CodeFirst 依据 [SugarColumn(IsJson=true)] 自动创建，
        ///    此处不再手工 ALTER COLUMN（那会引入 PostgreSQL 专属的 jsonb 语法）；
        ///  - 删除已废弃的 UploadDataName / UploadDataType / IsReupload 列。
        /// 全部通过 SqlSugar 的 DbMaintenance 通用 API 完成，PostgreSQL / MySQL / SQL Server 通用。
        /// </summary>
        private static void EnsureUploadDataSchema(ISqlSugarClient db)
        {
            try
            {
                EnsureSingleTableColumns(db, "UploadData");
                EnsureSingleTableColumns(db, "LocalData");
                // 数据查询按 (StationName, 时间区间) 过滤，加联合索引避免每次翻页 COUNT(*) 全表扫描
                EnsureStationTimeIndex(db, "UploadData");
                EnsureStationTimeIndex(db, "LocalData");
            }
            catch (Exception ex)
            {
                throw new Exception("迁移 UploadData/LocalData 表结构失败", ex);
            }
        }

        /// <summary>
        /// 为生产数据表建立 (StationName, Time) 联合索引。索引名带表名，存在则跳过。
        /// 注意：PostgreSQL 的索引名在 schema 内唯一（MySQL 是表内唯一），
        /// 因此索引名必须包含表名，否则 UploadData 与 LocalData 会冲突。
        /// 全部走 DbMaintenance 通用 API，不写任何数据库专有语法。
        /// </summary>
        private static void EnsureStationTimeIndex(ISqlSugarClient db, string tableName)
        {
            string indexName = "idx_" + tableName.ToLower() + "_station_time";
            try
            {
                if (!db.DbMaintenance.IsAnyTable(tableName, false))
                    return;

                var exists = db.DbMaintenance.GetIndexList(tableName)
                    .Any(x => string.Equals(x, indexName, StringComparison.OrdinalIgnoreCase));
                if (exists)
                    return;

                db.DbMaintenance.CreateIndex(tableName, new[] { "StationName", "Time" }, indexName);
            }
            catch (Exception ex)
            {
                // 索引创建失败不影响启动：查询仍可执行，只是可能较慢
                Error("System", $"创建索引 {tableName}.{indexName} 失败（非致命）: {ex.Message}", 9999, "System");
            }
        }

        private static void EnsureSingleTableColumns(ISqlSugarClient db, string tableName)
        {
            try
            {
                if (!db.DbMaintenance.IsAnyTable(tableName, false))
                    return;

                // 删除已废弃的列（先判断存在再删，避免依赖各库不同的 DROP COLUMN IF EXISTS 语法）
                foreach (var oldCol in new[] { "UploadDataName", "UploadDataType", "IsReupload" })
                {
                    try
                    {
                        if (db.DbMaintenance.IsAnyColumn(tableName, oldCol, false))
                            db.DbMaintenance.DropColumn(tableName, oldCol);
                    }
                    catch
                    {
                        // 单列删除失败不阻断整体迁移
                    }
                }
            }
            catch
            {
                // 结构检查失败不阻断表初始化，交由运行日志记载
            }
        }

        /// <summary>
        /// 物料表结构兼容（旧库升级）。
        ///
        /// InitTables 只在建表时生效，对已存在的表**不会补列**，因此新增字段必须在此显式补。
        /// 列类型通过 <c>DbColumnInfo</c> 的 <c>PropertyName</c> 交给 SqlSugar 按实体 C# 类型推导，
        /// 绝不能手写 "bit" 之类的具体类型名：PostgreSQL 没有 bit 布尔类型，
        /// 只能由 SqlSugar 按目标库映射（PostgreSQL boolean / MySQL tinyint(1) / SQL Server bit）。
        /// </summary>
        private static void EnsureMaterialInfoSchema(ISqlSugarClient db)
        {
            try
            {
                const string tableName = "MaterialInfo";
                if (!db.DbMaintenance.IsAnyTable(tableName, false))
                    return;

                AddColumnByEntity(db, tableName, typeof(MPS.Common.Models.MaterialInfo), "IsEnabled", "1");
                AddColumnByEntity(db, tableName, typeof(MPS.Common.Models.MaterialInfo), "Remark", null);
            }
            catch
            {
                // 升级失败不影响整体启动
            }
        }

        /// <summary>
        /// 按实体属性补齐缺失列：类型由 SqlSugar 依据 C# 类型自动映射，保证跨库兼容。
        /// </summary>
        private static void AddColumnByEntity(ISqlSugarClient db, string tableName, Type entityType, string propertyName, string defaultValue)
        {
            if (db.DbMaintenance.IsAnyColumn(tableName, propertyName, false))
                return;

            var prop = entityType.GetProperty(propertyName);
            if (prop == null) return;

            var column = new DbColumnInfo
            {
                DbColumnName = propertyName,
                IsNullable = true,
                PropertyName = propertyName,
                DataType = db.Ado.DbBind.GetDbTypeName(prop.PropertyType.Name)
            };

            // 补列时必须允许 NULL 或给默认值，否则已有数据行无法满足非空约束
            if (!string.IsNullOrEmpty(defaultValue))
            {
                column.DefaultValue = defaultValue;
                column.IsNullable = false;
            }

            db.DbMaintenance.AddColumn(tableName, column);
        }

        private static void EnsureUserOperationLogSchema(ISqlSugarClient db)
        {
            try
            {
                const string tableName = "u_operation_log";

                if (!db.DbMaintenance.IsAnyTable(tableName, false))
                    return;

                // 补齐 Level 列（旧库升级）。用 SqlSugar 通用 API，避免 PostgreSQL 的双引号
                // 与 MySQL 的反引号差异，也无需查询 information_schema。
                if (!db.DbMaintenance.IsAnyColumn(tableName, "Level", false))
                {
                    db.DbMaintenance.AddColumn(tableName, new DbColumnInfo
                    {
                        DbColumnName = "Level",
                        DataType = "varchar",
                        Length = 50,
                        IsNullable = true
                    });
                }
            }
            catch
            {
                // 升级失败不影响整体启动，运行日志将记载
            }
        }

        public static void EnsureDefaultAdminUser()
        {
            // 用户/角色/菜单/权限均在本地配置库
            var db = GetConfigDb();

            // 判断是否存在非 Firstadmin 的管理员用户（即用户自建管理员）
            var realAdminExists = db.Queryable<User>()
                .Any(u => u.RoleName == "Admin" && u.UserName != "Firstadmin");

            // 存在真正的管理员时，删除引导账户 Firstadmin
            if (realAdminExists)
            {
                db.Deleteable<User>().Where(u => u.UserName == "Firstadmin").ExecuteCommand();
                EnsureAdminRolePermissions(db);
                return;
            }

            // 仅当不存在任何管理员用户时才创建引导账户
            var adminExists = db.Queryable<User>().Any(u => u.RoleName == "Admin");

            if (!adminExists)
            {
                var newUser = new User
                {
                    UserName = "Firstadmin",
                    EmployeeId = "000000",
                    PasswordHash = HashPassword("123456", "MPS"),
                    Salt = "MPS",
                    RoleName = "Admin",
                    IsActive = true,
                    CreatedTime = DateTime.Now
                };

                db.Insertable(newUser).ExecuteCommand();

                // 创建引导账户时，为 Admin 角色授予按钮权限管理权限
                EnsureAdminRolePermissions(db);
            }
            else
            {
                // 已有管理员但就是 Firstadmin（adminExists 但 !realAdminExists）：
                // 仅补全 Admin 角色权限，不重复创建
                EnsureAdminRolePermissions(db);
            }
        }

        /// <summary>
        /// 确保 Admin 角色永久拥有按钮权限管理权限（编辑管理菜单等），防止权限丢失。
        /// </summary>
        private static void EnsureAdminRolePermissions(SqlSugar.ISqlSugarClient db)
        {
            try
            {
                var adminRole = db.Queryable<Role>().Where(r => r.RoleName == "Admin").First();
                if (adminRole == null) return;

                // 查找按钮权限管理相关的菜单（“编辑管理菜单”）
                var menu = db.Queryable<Menu>()
                    .Where(m => m.ElementName == "编辑管理菜单" || m.SubPage == "编辑管理菜单")
                    .First();

                if (menu == null)
                {
                    // 菜单表尚无该记录时，注册它
                    var m = new Menu
                    {
                        Page = "RoleView",
                        SubPage = "编辑管理菜单",
                        ElementName = "编辑管理菜单"
                    };
                    db.Insertable(m).ExecuteCommand();
                    menu = db.Queryable<Menu>()
                        .Where(x => x.ElementName == "编辑管理菜单")
                        .First();
                }

                if (menu != null)
                {
                    var roleMenuExists = db.Queryable<RoleMenu>()
                        .Any(rm => rm.RoleId == adminRole.Id && rm.MenuId == menu.Id);
                    if (!roleMenuExists)
                    {
                        db.Insertable(new RoleMenu { RoleId = adminRole.Id, MenuId = menu.Id }).ExecuteCommand();
                    }
                }
            }
            catch
            {
                // 权限初始化失败不阻断主流程
            }
        }

        /// <summary>
        /// 同步初始化默认角色管理关系（幂等）：
        ///  - Admin 管理所有非 Admin 等级；
        ///  - ME、PE 管理 PRDTL、PRDOP；
        ///  - PRDTL 管理 PRDOP。
        /// </summary>
        public static void EnsureDefaultRoleManages(SqlSugar.ISqlSugarClient db = null)
        {
            try
            {
                // 角色管理关系均在本地配置库
                if (db == null) db = GetConfigDb();
                if (db == null) return;

                var roles = db.Queryable<Role>().ToList();
                var roleId = new Func<string, int?>(name =>
                    roles.FirstOrDefault(r => string.Equals(r.RoleName, name, StringComparison.OrdinalIgnoreCase))?.Id);

                int? adminId = roleId("Admin");
                int? meId = roleId("ME");
                int? peId = roleId("PE");
                int? prdtlId = roleId("PRDTL");
                int? prdopId = roleId("PRDOP");

                // Manager -> Managed 关系对
                var relations = new List<(int m, int n)>();
                if (adminId.HasValue)
                {
                    if (meId.HasValue) relations.Add((adminId.Value, meId.Value));
                    if (peId.HasValue) relations.Add((adminId.Value, peId.Value));
                    if (prdtlId.HasValue) relations.Add((adminId.Value, prdtlId.Value));
                    if (prdopId.HasValue) relations.Add((adminId.Value, prdopId.Value));
                }
                if (meId.HasValue)
                {
                    if (prdtlId.HasValue) relations.Add((meId.Value, prdtlId.Value));
                    if (prdopId.HasValue) relations.Add((meId.Value, prdopId.Value));
                }
                if (peId.HasValue)
                {
                    if (prdtlId.HasValue) relations.Add((peId.Value, prdtlId.Value));
                    if (prdopId.HasValue) relations.Add((peId.Value, prdopId.Value));
                }
                if (prdtlId.HasValue && prdopId.HasValue)
                {
                    relations.Add((prdtlId.Value, prdopId.Value));
                }

                if (relations.Count == 0) return;

                var existing = db.Queryable<RoleManage>()
                    .Select(rm => new { rm.ManagerRoleId, rm.ManagedRoleId })
                    .ToList();
                var existingSet = new HashSet<string>(existing
                    .Select(e => e.ManagerRoleId + "_" + e.ManagedRoleId));

                foreach (var (m, n) in relations)
                {
                    string key = m + "_" + n;
                    if (existingSet.Contains(key)) continue;
                    db.Insertable(new RoleManage
                    {
                        ManagerRoleId = m,
                        ManagedRoleId = n,
                        CreatedTime = DateTime.Now
                    }).ExecuteCommand();
                    existingSet.Add(key);
                }
            }
            catch
            {
                // 管理关系初始化失败不阻断主流程
            }
        }

        public static string HashPassword(string password, string salt)
        {
            using (var sha256 = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(password + salt);
                byte[] hash = sha256.ComputeHash(bytes);
                return Convert.ToBase64String(hash);
            }
        }

        public static bool VerifyPassword(string password, string salt, string hash)
        {
            return HashPassword(password, salt) == hash;
        }


        public static Action ProgressInfoChange;

        public static Action<string> ProgressErrorChange;

        private static void WriteLog(Logger logger, string productID, string message, int code, string groupName)
        {
            try
            {
                // 读取调用点最近一次 LogLocalizer.Message 渲染所用的 key，填入 LogKey 列（用于展示时按界面语言重新渲染）
                string logKey = LogLocalizer.ConsumeLastRenderedKey();
                var logEvent = new LogEventInfo(LogLevel.Info, logger.Name, message);
                // 显式用当前时间，避免写入延迟导致时间失真
                logEvent.TimeStamp = DateTime.Now;
                logEvent.Properties["InterfaceName"] = groupName ?? "";
                logEvent.Properties["ProductID"] = productID ?? "";
                logEvent.Properties["Code"] = code.ToString();
                logEvent.Properties["LogKey"] = logKey ?? "";
                logger.Log(logEvent);
                ProgressInfoChange?.Invoke();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"DbContext.WriteLog failed: {ex.Message}");
            }
        }

        public static void Info(string productID, string message, int code, string GroupName)
        {
            WriteLog(_runLogger, productID, message, code, GroupName);
        }

        public static void MesInfo(string productID, string message, int code, string GroupName)
        {
            WriteLog(_mesLogger, productID, message, code, GroupName);
        }

        public static void Error(string productID, string message, int code, string GroupName)
        {
            try
            {
                string logKey = LogLocalizer.ConsumeLastRenderedKey();
                var logEvent = new LogEventInfo(LogLevel.Error, _errorLogger.Name, message);
                logEvent.TimeStamp = DateTime.Now;
                logEvent.Properties["InterfaceName"] = GroupName ?? "";
                logEvent.Properties["ProductID"] = productID ?? "";
                logEvent.Properties["Code"] = code.ToString();
                logEvent.Properties["LogKey"] = logKey ?? "";
                _errorLogger.Log(logEvent);
                ProgressErrorChange?.Invoke("");
            }
            catch (Exception ex)
            {
                ProgressErrorChange?.Invoke(ex.Message);
            }
        }

        #region 日志：key+参数 模式（落盘按『日志文件语言』渲染 + 记 LogKey 列；展示层可再按『界面语言』翻译）

        /// <summary>取当前配置的『日志文件语言』，为空回退 zh-CN。</summary>
        private static string LogFileLanguage
            => SystemConfigManager.Instance?.Config?.LogSettings?.LogFileLanguage ?? "zh-CN";

        /// <summary>按『日志文件语言』渲染 key+args（落盘文本）。</summary>
        private static string RenderByLogFileLanguage(string logKey, params object[] args)
            => LogLocalizer.Localize(logKey, LogFileLanguage, args);

        /// <summary>Info：key+参数模式，按日志文件语言渲染落盘。</summary>
        public static void InfoK(
            string productID, string logKey, int code, string groupName, params object[] args)
        {
            WriteLogK(_runLogger, productID, RenderByLogFileLanguage(logKey, args), logKey, code, groupName);
        }

        /// <summary>MesInfo：key+参数模式，按日志文件语言渲染落盘。</summary>
        public static void MesInfoK(
            string productID, string logKey, int code, string groupName, params object[] args)
        {
            WriteLogK(_mesLogger, productID, RenderByLogFileLanguage(logKey, args), logKey, code, groupName);
        }

        /// <summary>Error：key+参数模式，按日志文件语言渲染落盘。</summary>
        public static void ErrorK(
            string productID, string logKey, int code, string groupName, params object[] args)
        {
            string message = RenderByLogFileLanguage(logKey, args);
            try
            {
                var logEvent = new LogEventInfo(LogLevel.Error, _errorLogger.Name, message);
                logEvent.TimeStamp = DateTime.Now;
                logEvent.Properties["InterfaceName"] = groupName ?? "";
                logEvent.Properties["ProductID"] = productID ?? "";
                logEvent.Properties["Code"] = code.ToString();
                logEvent.Properties["LogKey"] = logKey ?? "";
                _errorLogger.Log(logEvent);
                ProgressErrorChange?.Invoke("");
            }
            catch (Exception ex)
            {
                ProgressErrorChange?.Invoke(ex.Message);
            }
        }

        /// <summary>写入 run/mes 日志（key 模式共用），显式填 LogKey。</summary>
        private static void WriteLogK(Logger logger, string productID, string message, string logKey, int code, string groupName)
        {
            try
            {
                var logEvent = new LogEventInfo(LogLevel.Info, logger.Name, message);
                logEvent.TimeStamp = DateTime.Now;
                logEvent.Properties["InterfaceName"] = groupName ?? "";
                logEvent.Properties["ProductID"] = productID ?? "";
                logEvent.Properties["Code"] = code.ToString();
                logEvent.Properties["LogKey"] = logKey ?? "";
                logger.Log(logEvent);
                ProgressInfoChange?.Invoke();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"DbContext.WriteLog failed: {ex.Message}");
            }
        }

        #endregion

        #region 仓储
        // 配置类与鉴权类仓储一律走本地配置库（GetConfigDb），多工位共库时互不干扰
        public static SimpleClient<User> UserDb => new SimpleClient<User>(GetConfigDb());
        public static SimpleClient<Role> RoleDb => new SimpleClient<Role>(GetConfigDb());
        public static SimpleClient<Menu> MenuDb => new SimpleClient<Menu>(GetConfigDb());
        public static SimpleClient<RoleMenu> RoleMenuDb => new SimpleClient<RoleMenu>(GetConfigDb());
        public static SimpleClient<UserRole> UserRoleDb => new SimpleClient<UserRole>(GetConfigDb());
        #endregion

    }
}
