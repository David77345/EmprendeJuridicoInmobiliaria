BEGIN;

CREATE SCHEMA IF NOT EXISTS security;
CREATE SCHEMA IF NOT EXISTS audit;
CREATE SCHEMA IF NOT EXISTS parties;
CREATE SCHEMA IF NOT EXISTS properties;
CREATE SCHEMA IF NOT EXISTS leases;
CREATE SCHEMA IF NOT EXISTS documents;
CREATE SCHEMA IF NOT EXISTS finance;
CREATE SCHEMA IF NOT EXISTS maintenance;
CREATE SCHEMA IF NOT EXISTS system;

CREATE EXTENSION IF NOT EXISTS btree_gist;

CREATE TABLE IF NOT EXISTS security.user_accounts (
  id uuid PRIMARY KEY,
  username varchar(100) NOT NULL,
  display_name varchar(200) NOT NULL,
  password_hash text NOT NULL,
  account_type varchar(40) NOT NULL CHECK (account_type IN ('SystemAdministrator','DeveloperAdministrator')),
  is_active boolean NOT NULL DEFAULT true,
  must_change_password boolean NOT NULL DEFAULT false,
  failed_login_count integer NOT NULL DEFAULT 0 CHECK (failed_login_count >= 0),
  lockout_end_at timestamptz NULL,
  last_login_at timestamptz NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT uq_user_accounts_username UNIQUE (username)
);

CREATE TABLE IF NOT EXISTS security.user_sessions (
  id uuid PRIMARY KEY,
  user_account_id uuid NOT NULL REFERENCES security.user_accounts(id),
  created_at timestamptz NOT NULL DEFAULT now(),
  expires_at timestamptz NOT NULL,
  revoked_at timestamptz NULL,
  ip_address varchar(100) NULL,
  user_agent varchar(500) NULL
);
CREATE INDEX IF NOT EXISTS ix_user_sessions_user_account_id ON security.user_sessions(user_account_id);

CREATE TABLE IF NOT EXISTS security.login_attempts (
  id uuid PRIMARY KEY,
  username varchar(100) NOT NULL,
  succeeded boolean NOT NULL,
  attempted_at timestamptz NOT NULL DEFAULT now(),
  ip_address varchar(100) NULL,
  failure_reason varchar(200) NULL
);
CREATE INDEX IF NOT EXISTS ix_login_attempts_attempted_at ON security.login_attempts(attempted_at DESC);

CREATE TABLE IF NOT EXISTS audit.audit_events (
  id uuid PRIMARY KEY,
  user_account_id uuid NULL REFERENCES security.user_accounts(id),
  username varchar(100) NULL,
  action varchar(100) NOT NULL,
  entity_type varchar(100) NULL,
  entity_id uuid NULL,
  outcome varchar(30) NOT NULL DEFAULT 'Success',
  reason text NULL,
  details jsonb NULL,
  ip_address varchar(100) NULL,
  correlation_id varchar(100) NULL,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_audit_events_created_at ON audit.audit_events(created_at DESC);
CREATE INDEX IF NOT EXISTS ix_audit_events_entity ON audit.audit_events(entity_type, entity_id);

CREATE TABLE IF NOT EXISTS parties.parties (
  id uuid PRIMARY KEY,
  party_type varchar(30) NOT NULL CHECK (party_type IN ('Person','Organization')),
  display_name varchar(250) NOT NULL,
  primary_phone varchar(50) NULL,
  primary_email varchar(250) NULL,
  notification_address varchar(500) NULL,
  city varchar(150) NULL,
  department varchar(150) NULL,
  country varchar(100) NOT NULL DEFAULT 'Colombia',
  observations text NULL,
  privacy_authorization_status varchar(30) NOT NULL DEFAULT 'Pending' CHECK (privacy_authorization_status IN ('Pending','Granted','Denied','NotRequired')),
  status varchar(30) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active','Archived')),
  archived_at timestamptz NULL,
  archive_reason text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_parties_display_name ON parties.parties(lower(display_name));
CREATE INDEX IF NOT EXISTS ix_parties_status ON parties.parties(status);

CREATE TABLE IF NOT EXISTS parties.person_details (
  party_id uuid PRIMARY KEY REFERENCES parties.parties(id) ON DELETE CASCADE,
  full_name varchar(250) NOT NULL,
  identification_type varchar(20) NOT NULL CHECK (identification_type IN ('CC','CE','PPT','PEP','NIT','Other')),
  identification_number varchar(80) NOT NULL,
  occupation varchar(200) NULL,
  CONSTRAINT uq_person_identification UNIQUE (identification_type, identification_number)
);

CREATE TABLE IF NOT EXISTS parties.organization_details (
  party_id uuid PRIMARY KEY REFERENCES parties.parties(id) ON DELETE CASCADE,
  legal_name varchar(250) NOT NULL,
  tax_identification_number varchar(80) NOT NULL,
  legal_representative_name varchar(250) NULL,
  CONSTRAINT uq_organization_tax_id UNIQUE (tax_identification_number)
);

CREATE TABLE IF NOT EXISTS parties.bank_accounts (
  id uuid PRIMARY KEY,
  party_id uuid NOT NULL REFERENCES parties.parties(id),
  bank_name varchar(150) NOT NULL,
  account_type varchar(40) NOT NULL,
  account_number_masked varchar(80) NOT NULL,
  account_number_encrypted text NULL,
  is_primary boolean NOT NULL DEFAULT false,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_bank_accounts_party_id ON parties.bank_accounts(party_id);

CREATE TABLE IF NOT EXISTS properties.properties (
  id uuid PRIMARY KEY,
  property_type varchar(40) NOT NULL DEFAULT 'Building' CHECK (property_type IN ('Building','House','Commercial','Other')),
  name varchar(250) NOT NULL,
  address varchar(500) NOT NULL,
  city varchar(150) NOT NULL,
  department varchar(150) NOT NULL DEFAULT 'Antioquia',
  country varchar(100) NOT NULL DEFAULT 'Colombia',
  real_estate_registration varchar(100) NULL,
  cadastral_reference varchar(100) NULL,
  legal_notes text NULL,
  status varchar(30) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active','Inactive','Archived')),
  archived_at timestamptz NULL,
  archive_reason text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_properties_address ON properties.properties(lower(address));

CREATE TABLE IF NOT EXISTS properties.property_units (
  id uuid PRIMARY KEY,
  property_id uuid NOT NULL REFERENCES properties.properties(id),
  unit_type varchar(40) NOT NULL DEFAULT 'Apartment' CHECK (unit_type IN ('Apartment','House','CommercialUnit','Parking','Storage','Room','Other')),
  unit_number varchar(100) NOT NULL,
  floor varchar(50) NULL,
  bedrooms integer NULL CHECK (bedrooms IS NULL OR bedrooms >= 0),
  bathrooms numeric(4,1) NULL CHECK (bathrooms IS NULL OR bathrooms >= 0),
  area_sqm numeric(12,2) NULL CHECK (area_sqm IS NULL OR area_sqm >= 0),
  status varchar(30) NOT NULL DEFAULT 'Available' CHECK (status IN ('Draft','Available','Reserved','Leased','UnderMaintenance','Inactive','Archived')),
  notes text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT uq_property_units_property_number UNIQUE (property_id, unit_number)
);
CREATE INDEX IF NOT EXISTS ix_property_units_property_id ON properties.property_units(property_id);
CREATE INDEX IF NOT EXISTS ix_property_units_status ON properties.property_units(status);

CREATE TABLE IF NOT EXISTS properties.property_ownerships (
  id uuid PRIMARY KEY,
  property_id uuid NOT NULL REFERENCES properties.properties(id),
  party_id uuid NOT NULL REFERENCES parties.parties(id),
  ownership_percentage numeric(5,2) NOT NULL CHECK (ownership_percentage > 0 AND ownership_percentage <= 100),
  starts_on date NOT NULL DEFAULT current_date,
  ends_on date NULL,
  is_payment_recipient boolean NOT NULL DEFAULT false,
  notes text NULL,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_property_ownerships_property_id ON properties.property_ownerships(property_id);

CREATE TABLE IF NOT EXISTS leases.contract_number_sequences (
  year integer PRIMARY KEY CHECK (year BETWEEN 2000 AND 9999),
  last_value integer NOT NULL CHECK (last_value > 0),
  updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS leases.lease_contracts (
  id uuid PRIMARY KEY,
  contract_number varchar(80) NOT NULL UNIQUE,
  contract_type varchar(40) NOT NULL CHECK (contract_type IN ('Individual','Joint','Shared','BoardingHouse','Other')),
  property_unit_id uuid NOT NULL REFERENCES properties.property_units(id),
  contract_place varchar(150) NULL,
  signed_date date NULL,
  start_date date NOT NULL,
  end_date date NOT NULL,
  status varchar(40) NOT NULL DEFAULT 'Draft' CHECK (status IN ('Draft','UnderReview','PendingSignatures','Signed','Active','ExpiringSoon','TerminationInProgress','Terminated','Settled','Archived')),
  destination_type varchar(100) NOT NULL DEFAULT 'Residential',
  rent_amount numeric(19,2) NOT NULL CHECK (rent_amount >= 0),
  payment_day smallint NOT NULL CHECK (payment_day BETWEEN 1 AND 31),
  payment_timing varchar(30) NOT NULL DEFAULT 'Advance' CHECK (payment_timing IN ('Advance','Arrears')),
  payment_instructions text NULL,
  administration_fee numeric(19,2) NULL CHECK (administration_fee IS NULL OR administration_fee >= 0),
  security_deposit numeric(19,2) NULL CHECK (security_deposit IS NULL OR security_deposit >= 0),
  notice_months integer NULL CHECK (notice_months IS NULL OR notice_months >= 0),
  next_increase_date date NULL,
  notes text NULL,
  archived_at timestamptz NULL,
  archive_reason text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ck_lease_contract_dates CHECK (end_date > start_date)
);
CREATE INDEX IF NOT EXISTS ix_lease_contracts_unit ON leases.lease_contracts(property_unit_id);
CREATE INDEX IF NOT EXISTS ix_lease_contracts_status ON leases.lease_contracts(status);
CREATE INDEX IF NOT EXISTS ix_lease_contracts_end_date ON leases.lease_contracts(end_date);

DO $$
BEGIN
  IF NOT EXISTS (
    SELECT 1 FROM pg_constraint
    WHERE conname = 'ex_lease_contracts_active_overlap'
      AND conrelid = 'leases.lease_contracts'::regclass
  ) THEN
    ALTER TABLE leases.lease_contracts
      ADD CONSTRAINT ex_lease_contracts_active_overlap
      EXCLUDE USING gist (
        property_unit_id WITH =,
        daterange(start_date, end_date, '[]') WITH &&
      )
      WHERE (status IN ('Signed','Active','ExpiringSoon','TerminationInProgress'));
  END IF;
END $$;

CREATE TABLE IF NOT EXISTS leases.lease_parties (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NOT NULL REFERENCES leases.lease_contracts(id) ON DELETE CASCADE,
  party_id uuid NOT NULL REFERENCES parties.parties(id),
  party_role varchar(50) NOT NULL CHECK (party_role IN ('Landlord','Owner','Lessee','CoLessee','JointDebtor','SolidaryLessee','LegalRepresentative','PropertyManager')),
  is_primary boolean NOT NULL DEFAULT false,
  notes text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT uq_lease_party_role UNIQUE (lease_contract_id, party_id, party_role)
);
CREATE INDEX IF NOT EXISTS ix_lease_parties_contract ON leases.lease_parties(lease_contract_id);

CREATE TABLE IF NOT EXISTS leases.commission_rules (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NOT NULL REFERENCES leases.lease_contracts(id) ON DELETE CASCADE,
  calculation_type varchar(30) NOT NULL CHECK (calculation_type IN ('Percentage','FixedAmount')),
  percentage numeric(8,4) NULL,
  fixed_amount numeric(19,2) NULL,
  calculation_base varchar(50) NOT NULL DEFAULT 'Rent',
  effective_from date NOT NULL,
  effective_to date NULL,
  notes text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ck_commission_rule_value CHECK (
    (calculation_type='Percentage' AND percentage IS NOT NULL AND percentage >= 0)
    OR (calculation_type='FixedAmount' AND fixed_amount IS NOT NULL AND fixed_amount >= 0)
  )
);

CREATE TABLE IF NOT EXISTS leases.late_interest_rules (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NOT NULL REFERENCES leases.lease_contracts(id) ON DELETE CASCADE,
  formula_type varchar(50) NOT NULL DEFAULT 'ManualRate',
  annual_rate numeric(10,6) NULL,
  grace_days integer NOT NULL DEFAULT 0 CHECK (grace_days >= 0),
  effective_from date NOT NULL,
  effective_to date NULL,
  source_notes text NULL,
  requires_manual_confirmation boolean NOT NULL DEFAULT true,
  created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS leases.penalty_rules (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NOT NULL REFERENCES leases.lease_contracts(id) ON DELETE CASCADE,
  penalty_type varchar(50) NOT NULL,
  calculation_type varchar(30) NOT NULL CHECK (calculation_type IN ('FixedAmount','RentMultiple','Percentage')),
  value numeric(19,4) NOT NULL CHECK (value >= 0),
  application_condition text NULL,
  requires_manual_confirmation boolean NOT NULL DEFAULT true,
  created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS leases.contract_clauses (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NOT NULL REFERENCES leases.lease_contracts(id) ON DELETE CASCADE,
  clause_number varchar(30) NULL,
  title varchar(250) NOT NULL,
  clause_text text NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS leases.handover_inspections (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NOT NULL REFERENCES leases.lease_contracts(id),
  inspection_type varchar(30) NOT NULL CHECK (inspection_type IN ('Delivery','Return','Periodic')),
  inspection_date date NOT NULL,
  status varchar(30) NOT NULL DEFAULT 'Draft' CHECK (status IN ('Draft','Completed','Signed','Archived')),
  meter_notes text NULL,
  general_notes text NULL,
  created_by_user_account_id uuid NULL REFERENCES security.user_accounts(id),
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_handover_inspections_contract ON leases.handover_inspections(lease_contract_id, inspection_date DESC);

CREATE TABLE IF NOT EXISTS leases.inventory_items (
  id uuid PRIMARY KEY,
  handover_inspection_id uuid NOT NULL REFERENCES leases.handover_inspections(id) ON DELETE CASCADE,
  area_name varchar(150) NOT NULL,
  item_name varchar(250) NOT NULL,
  quantity numeric(12,2) NOT NULL DEFAULT 1 CHECK (quantity >= 0),
  condition_status varchar(30) NOT NULL DEFAULT 'Good' CHECK (condition_status IN ('New','Good','Acceptable','Damaged','Missing','NotApplicable')),
  description text NULL,
  observations text NULL,
  sort_order integer NOT NULL DEFAULT 0,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_inventory_items_inspection ON leases.inventory_items(handover_inspection_id, sort_order, area_name, item_name);

CREATE TABLE IF NOT EXISTS documents.documents (
  id uuid PRIMARY KEY,
  title varchar(300) NOT NULL,
  document_type varchar(80) NOT NULL,
  confidentiality varchar(30) NOT NULL DEFAULT 'Confidential' CHECK (confidentiality IN ('Internal','Confidential','Restricted')),
  status varchar(30) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active','Archived')),
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS documents.document_versions (
  id uuid PRIMARY KEY,
  document_id uuid NOT NULL REFERENCES documents.documents(id) ON DELETE CASCADE,
  version_number integer NOT NULL CHECK (version_number > 0),
  original_file_name varchar(500) NOT NULL,
  stored_file_name varchar(300) NOT NULL,
  storage_path varchar(1000) NOT NULL,
  extension varchar(20) NOT NULL,
  mime_type varchar(200) NOT NULL,
  size_bytes bigint NOT NULL CHECK (size_bytes >= 0),
  sha256_hash char(64) NOT NULL,
  version_status varchar(30) NOT NULL DEFAULT 'Draft' CHECK (version_status IN ('Draft','Reviewed','Signed','Superseded','Archived')),
  observations text NULL,
  created_by_user_account_id uuid NULL REFERENCES security.user_accounts(id),
  created_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT uq_document_version UNIQUE (document_id, version_number),
  CONSTRAINT uq_document_hash UNIQUE (document_id, sha256_hash)
);
CREATE INDEX IF NOT EXISTS ix_document_versions_document ON documents.document_versions(document_id, version_number DESC);

CREATE TABLE IF NOT EXISTS documents.document_links (
  id uuid PRIMARY KEY,
  document_id uuid NOT NULL REFERENCES documents.documents(id) ON DELETE CASCADE,
  entity_type varchar(80) NOT NULL,
  entity_id uuid NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT uq_document_link UNIQUE (document_id, entity_type, entity_id)
);
CREATE INDEX IF NOT EXISTS ix_document_links_entity ON documents.document_links(entity_type, entity_id);

CREATE TABLE IF NOT EXISTS documents.document_access_logs (
  id uuid PRIMARY KEY,
  document_version_id uuid NOT NULL REFERENCES documents.document_versions(id),
  user_account_id uuid NULL REFERENCES security.user_accounts(id),
  action varchar(30) NOT NULL CHECK (action IN ('Upload','View','Download')),
  created_at timestamptz NOT NULL DEFAULT now(),
  ip_address varchar(100) NULL
);

CREATE TABLE IF NOT EXISTS finance.charges (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NOT NULL REFERENCES leases.lease_contracts(id),
  concept varchar(50) NOT NULL CHECK (concept IN ('Rent','AdministrationFee','UtilityService','Commission','Stationery','Tax','LateInterest','Penalty','Repair','Other')),
  description varchar(500) NOT NULL,
  amount numeric(19,2) NOT NULL CHECK (amount > 0),
  due_date date NOT NULL,
  period_start date NULL,
  period_end date NULL,
  status varchar(30) NOT NULL DEFAULT 'Posted' CHECK (status IN ('Draft','Posted','PartiallyPaid','Paid','Overdue','Reversed','Archived')),
  created_at timestamptz NOT NULL DEFAULT now(),
  reversed_at timestamptz NULL,
  reversal_reason text NULL
);
CREATE INDEX IF NOT EXISTS ix_charges_contract ON finance.charges(lease_contract_id);
CREATE INDEX IF NOT EXISTS ix_charges_due_date ON finance.charges(due_date);

CREATE TABLE IF NOT EXISTS finance.payments (
  id uuid PRIMARY KEY,
  lease_contract_id uuid NULL REFERENCES leases.lease_contracts(id),
  amount numeric(19,2) NOT NULL CHECK (amount > 0),
  payment_date date NOT NULL,
  reference varchar(200) NULL,
  payment_method varchar(50) NOT NULL DEFAULT 'BankTransfer',
  status varchar(40) NOT NULL DEFAULT 'Confirmed' CHECK (status IN ('PendingIdentification','Confirmed','PartiallyAllocated','FullyAllocated','Reversed','Refunded')),
  observations text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  reversed_at timestamptz NULL,
  reversal_reason text NULL
);
CREATE INDEX IF NOT EXISTS ix_payments_contract ON finance.payments(lease_contract_id);
CREATE INDEX IF NOT EXISTS ix_payments_date ON finance.payments(payment_date DESC);

CREATE TABLE IF NOT EXISTS finance.payment_allocations (
  id uuid PRIMARY KEY,
  payment_id uuid NOT NULL REFERENCES finance.payments(id),
  charge_id uuid NOT NULL REFERENCES finance.charges(id),
  amount numeric(19,2) NOT NULL CHECK (amount > 0),
  created_at timestamptz NOT NULL DEFAULT now(),
  reversed_at timestamptz NULL,
  reversal_reason text NULL
);
CREATE INDEX IF NOT EXISTS ix_payment_allocations_payment ON finance.payment_allocations(payment_id);
CREATE INDEX IF NOT EXISTS ix_payment_allocations_charge ON finance.payment_allocations(charge_id);

CREATE TABLE IF NOT EXISTS finance.owner_settlements (
  id uuid PRIMARY KEY,
  property_id uuid NOT NULL REFERENCES properties.properties(id),
  owner_party_id uuid NOT NULL REFERENCES parties.parties(id),
  period_start date NOT NULL,
  period_end date NOT NULL,
  gross_income numeric(19,2) NOT NULL DEFAULT 0,
  deductions numeric(19,2) NOT NULL DEFAULT 0,
  net_amount numeric(19,2) NOT NULL DEFAULT 0,
  status varchar(30) NOT NULL DEFAULT 'Draft' CHECK (status IN ('Draft','Confirmed','Paid','Archived')),
  notes text NULL,
  created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS maintenance.maintenance_records (
  id uuid PRIMARY KEY,
  property_unit_id uuid NOT NULL REFERENCES properties.property_units(id),
  lease_contract_id uuid NULL REFERENCES leases.lease_contracts(id),
  title varchar(250) NOT NULL,
  description text NOT NULL,
  priority varchar(30) NOT NULL DEFAULT 'Normal' CHECK (priority IN ('Low','Normal','High','Urgent')),
  status varchar(40) NOT NULL DEFAULT 'Reported' CHECK (status IN ('Reported','Classified','AwaitingQuote','AwaitingApproval','Approved','Assigned','InProgress','Completed','Verified','Closed','Rejected','Cancelled')),
  economic_responsibility varchar(30) NOT NULL DEFAULT 'Owner' CHECK (economic_responsibility IN ('Owner','Lessee','Company','Insurer','Shared','Undetermined')),
  estimated_cost numeric(19,2) NULL,
  actual_cost numeric(19,2) NULL,
  reported_date date NOT NULL DEFAULT current_date,
  completed_date date NULL,
  notes text NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_maintenance_unit ON maintenance.maintenance_records(property_unit_id);
CREATE INDEX IF NOT EXISTS ix_maintenance_status ON maintenance.maintenance_records(status);

CREATE TABLE IF NOT EXISTS system.application_settings (
  setting_key varchar(150) PRIMARY KEY,
  setting_value text NOT NULL,
  description text NULL,
  updated_at timestamptz NOT NULL DEFAULT now()
);

INSERT INTO system.application_settings(setting_key,setting_value,description) VALUES
 ('application.display_name','GESTOR EMPRENDEMOS SOLUCIONES JURÍDICAS','Nombre visible'),
 ('files.max_bytes','52428800','Límite de 50 MB'),
 ('contract.numbering.pattern','ESJ-{YEAR}-{SEQUENCE:5}','Referencia anual inspirada en SECOP II'),
 ('retention.default_years','10','Valor provisional sujeto a matriz jurídica'),
 ('taxes.enabled','false','Impuestos internos desactivados por defecto')
ON CONFLICT (setting_key) DO NOTHING;

COMMIT;
