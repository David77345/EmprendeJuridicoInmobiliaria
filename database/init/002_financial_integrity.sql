BEGIN;

-- NOT VALID preserves existing records for review while enforcing the rule on
-- new writes. No historical financial information is rewritten by this migration.
ALTER TABLE leases.commission_rules
  ADD CONSTRAINT ck_commission_rule_dates
  CHECK (effective_to IS NULL OR effective_to >= effective_from) NOT VALID;
ALTER TABLE leases.commission_rules
  ADD CONSTRAINT ck_commission_percentage_range
  CHECK (percentage IS NULL OR percentage BETWEEN 0 AND 100) NOT VALID;
ALTER TABLE leases.late_interest_rules
  ADD CONSTRAINT ck_late_interest_rule_dates
  CHECK (effective_to IS NULL OR effective_to >= effective_from) NOT VALID;
ALTER TABLE leases.late_interest_rules
  ADD CONSTRAINT ck_late_interest_nonnegative_rate
  CHECK (annual_rate IS NULL OR annual_rate >= 0) NOT VALID;
ALTER TABLE maintenance.maintenance_records
  ADD CONSTRAINT ck_maintenance_nonnegative_costs
  CHECK ((estimated_cost IS NULL OR estimated_cost >= 0) AND
         (actual_cost IS NULL OR actual_cost >= 0)) NOT VALID;

COMMIT;
