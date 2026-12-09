-- Company ERP: PostgreSQL bootstrap.
--
-- Creates, idempotently, the roles, the two databases, their schemas and the least-privilege grants. It never drops or alters
-- anything it did not create, and it refuses to touch a database that exists but is not owned by the expected owner role.
-- Run it as a PostgreSQL superuser (it needs CREATE ROLE and CREATE DATABASE); the tables themselves are created later by the
-- DbMigrator, using the owner roles.
--
--   psql -d postgres -X -v ON_ERROR_STOP=1 -f scripts/db/bootstrap.sql
--
-- Variables (all optional):
--   main_db, activity_db                         database names; default mainDB and activitylog (tests use mainDB_test, activitylog_test)
--   main_owner_pw, identity_app_pw, administration_app_pw, activity_owner_pw, activity_app_pw
--                                                passwords to set; omitted ones are left as they are (local trust authentication ignores them)
--
-- Roles (cluster-wide, created once):
--   erp_main_owner          owns mainDB, runs its migrations; no use at run time
--   erp_identity_app        Identity service at run time: DML on schema identity only
--   erp_administration_app  Administration service at run time: DML on schema administration only
--   erp_activity_owner      owns activitylog, runs its migrations
--   erp_activity_app        Audit service at run time: INSERT and SELECT on schema activity only

-- Stop at the first error, whatever the caller passed: a half-applied bootstrap is worse than none.
\set ON_ERROR_STOP on

\if :{?main_db} \else \set main_db mainDB \endif
\if :{?activity_db} \else \set activity_db activitylog \endif

\echo Bootstrapping databases :"main_db" and :"activity_db"

-- ---------------------------------------------------------------------------------------------------------------------
-- Roles
-- ---------------------------------------------------------------------------------------------------------------------
SELECT format('CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION', role_name)
FROM (VALUES ('erp_main_owner'), ('erp_identity_app'), ('erp_administration_app'), ('erp_activity_owner'), ('erp_activity_app')) AS roles(role_name)
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = roles.role_name)
\gexec

\if :{?main_owner_pw}
  ALTER ROLE erp_main_owner PASSWORD :'main_owner_pw';
\endif
\if :{?identity_app_pw}
  ALTER ROLE erp_identity_app PASSWORD :'identity_app_pw';
\endif
\if :{?administration_app_pw}
  ALTER ROLE erp_administration_app PASSWORD :'administration_app_pw';
\endif
\if :{?activity_owner_pw}
  ALTER ROLE erp_activity_owner PASSWORD :'activity_owner_pw';
\endif
\if :{?activity_app_pw}
  ALTER ROLE erp_activity_app PASSWORD :'activity_app_pw';
\endif

-- ---------------------------------------------------------------------------------------------------------------------
-- Databases (the name is case-sensitive: mainDB is created quoted)
-- ---------------------------------------------------------------------------------------------------------------------
SELECT format('CREATE DATABASE %I OWNER erp_main_owner', :'main_db')
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = :'main_db')
\gexec

SELECT format('CREATE DATABASE %I OWNER erp_activity_owner', :'activity_db')
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = :'activity_db')
\gexec

-- Safety: never reconfigure a database somebody else owns.
SELECT (pg_get_userbyid(datdba) = 'erp_main_owner') AS main_ok FROM pg_database WHERE datname = :'main_db' \gset
SELECT (pg_get_userbyid(datdba) = 'erp_activity_owner') AS activity_ok FROM pg_database WHERE datname = :'activity_db' \gset
\if :main_ok \else
  \echo ERROR: database :"main_db" exists but is not owned by erp_main_owner. Refusing to modify it.
  DO $$ BEGIN RAISE EXCEPTION 'refusing to modify a database the platform does not own'; END $$;
\endif
\if :activity_ok \else
  \echo ERROR: database :"activity_db" exists but is not owned by erp_activity_owner. Refusing to modify it.
  DO $$ BEGIN RAISE EXCEPTION 'refusing to modify a database the platform does not own'; END $$;
\endif

REVOKE CONNECT ON DATABASE :"main_db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"main_db" TO erp_main_owner, erp_identity_app, erp_administration_app;

REVOKE CONNECT ON DATABASE :"activity_db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"activity_db" TO erp_activity_owner, erp_activity_app;

-- ---------------------------------------------------------------------------------------------------------------------
-- mainDB: one schema per service, each reachable only by its own application role
-- ---------------------------------------------------------------------------------------------------------------------
\connect :"main_db"

REVOKE ALL ON SCHEMA public FROM PUBLIC;

CREATE SCHEMA IF NOT EXISTS identity AUTHORIZATION erp_main_owner;
CREATE SCHEMA IF NOT EXISTS administration AUTHORIZATION erp_main_owner;

GRANT USAGE ON SCHEMA identity TO erp_identity_app;
GRANT USAGE ON SCHEMA administration TO erp_administration_app;

-- Tables and sequences the owner creates later (through migrations) are granted automatically.
ALTER DEFAULT PRIVILEGES FOR ROLE erp_main_owner IN SCHEMA identity
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO erp_identity_app;
ALTER DEFAULT PRIVILEGES FOR ROLE erp_main_owner IN SCHEMA identity
  GRANT USAGE, SELECT ON SEQUENCES TO erp_identity_app;

ALTER DEFAULT PRIVILEGES FOR ROLE erp_main_owner IN SCHEMA administration
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO erp_administration_app;
ALTER DEFAULT PRIVILEGES FOR ROLE erp_main_owner IN SCHEMA administration
  GRANT USAGE, SELECT ON SEQUENCES TO erp_administration_app;

-- ---------------------------------------------------------------------------------------------------------------------
-- activitylog: the application role can only append and read. A trigger created by the migration also refuses UPDATE and
-- DELETE for everyone, the owner included.
-- ---------------------------------------------------------------------------------------------------------------------
\connect :"activity_db"

REVOKE ALL ON SCHEMA public FROM PUBLIC;

CREATE SCHEMA IF NOT EXISTS activity AUTHORIZATION erp_activity_owner;
GRANT USAGE ON SCHEMA activity TO erp_activity_app;

ALTER DEFAULT PRIVILEGES FOR ROLE erp_activity_owner IN SCHEMA activity
  GRANT SELECT, INSERT ON TABLES TO erp_activity_app;
ALTER DEFAULT PRIVILEGES FOR ROLE erp_activity_owner IN SCHEMA activity
  GRANT USAGE, SELECT ON SEQUENCES TO erp_activity_app;

\echo Done.
