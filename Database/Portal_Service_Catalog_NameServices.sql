/* Dashboard cards for the Name Availability / Name Change services.
   Run on NewEODB after the three *_Tables.sql scripts. Safe to run twice. */

IF NOT EXISTS (SELECT 1 FROM PortalServiceConfig WHERE ServiceId = 1062 AND InServiceController = 'NameAvailability')
INSERT INTO PortalServiceConfig (ServiceId, Section, DeptCode, Title, Description, Icon, Accent, ButtonText, InServiceController, InServiceAction, TokenParameterName, OpenInNewTab, SortOrder, IsActive)
VALUES (1062, 'InService', 19, 'Society Name Availability', 'Check whether a society name is available', N'🔎', 2, 'Check Name', 'NameAvailability', 'Index', 'token', 0, 110, 1);

IF NOT EXISTS (SELECT 1 FROM PortalServiceConfig WHERE ServiceId = 1132 AND InServiceController = 'NameAvailabilityFirm')
INSERT INTO PortalServiceConfig (ServiceId, Section, DeptCode, Title, Description, Icon, Accent, ButtonText, InServiceController, InServiceAction, TokenParameterName, OpenInNewTab, SortOrder, IsActive)
VALUES (1132, 'InService', 19, 'Firm Name Availability', 'Check whether a firm name is available', N'🔎', 2, 'Check Name', 'NameAvailabilityFirm', 'Index', 'token', 0, 111, 1);

IF NOT EXISTS (SELECT 1 FROM PortalServiceConfig WHERE ServiceId = 1455 AND InServiceController = 'SocietyNameChange')
INSERT INTO PortalServiceConfig (ServiceId, Section, DeptCode, Title, Description, Icon, Accent, ButtonText, InServiceController, InServiceAction, TokenParameterName, OpenInNewTab, SortOrder, IsActive)
VALUES (1455, 'InService', 19, 'Society Name Change', 'Apply to change a society name', N'✏️', 3, 'Apply', 'SocietyNameChange', 'Index', 'token', 0, 112, 1);

IF NOT EXISTS (SELECT 1 FROM PortalServiceConfig WHERE ServiceId = 1454 AND InServiceController = 'FirmNameChange')
INSERT INTO PortalServiceConfig (ServiceId, Section, DeptCode, Title, Description, Icon, Accent, ButtonText, InServiceController, InServiceAction, TokenParameterName, OpenInNewTab, SortOrder, IsActive)
VALUES (1454, 'InService', 19, 'Firm Name Change', 'Apply to change a firm name', N'✏️', 3, 'Apply', 'FirmNameChange', 'Index', 'token', 0, 113, 1);