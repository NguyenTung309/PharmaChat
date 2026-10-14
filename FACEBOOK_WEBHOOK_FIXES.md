# Facebook Webhook Integration Fixes

This document documents the fixes applied to resolve the Facebook webhook message ingestion issues in PharmaChat.

## Issues Identified and Fixed

### 1. Configuration Issues (Primary Cause) ✅ FIXED
**Problem**: The appsettings.json file contained placeholder values for Meta:AppId and Meta:AppSecret.

**Solution**: Updated with real Meta credentials:
- AppId: 1577857014368483
- AppSecret: e7f04310daf28938e28d3f3944f8fda6

**Impact**: Without real credentials, all webhook requests from Facebook would be rejected with 401 Unauthorized.

### 2. OAuth Callback Returns JSON ✅ FIXED
**Problem**: The OAuth callback endpoint returned JSON instead of a user-friendly HTML page.

**Solution**: Updated MetaEndpoints.cs to return HTML pages with success/error messages in Vietnamese.

**Impact**: Users now see a professional success page after OAuth authentication.

### 3. Missing Webhook Subscription Diagnostics ✅ FIXED
**Problem**: No way to verify if pages are actually subscribed to webhooks.

**Solution**: Added diagnostics endpoint /api/admin/meta/diagnostics that checks:
- Meta configuration (appId, appSecret, webhookVerifyToken, encryptionKey)
- Connection status (active/disconnected)
- Synced pages list and status
- Webhook subscription status for each page

**Impact**: Users and admins can now run diagnostics to identify exactly why messages aren't being received.

### 4. Missing Webhook Subscription Status Verification ✅ FIXED
**Problem**: The SubscribePageWebhooksAsync method called the API but didn't verify actual subscription status.

**Solution**: Added two new methods to MetaService.cs:
1. GetWebhookSubscriptionStatusAsync(string pageExternalId, CancellationToken ct)
2. VerifyWebhookDeliveryAsync(Guid tenantId, CancellationToken ct)

**Impact**: Now verifies that pages are actually subscribed and receiving webhook data.

## How to Use the Fixes

### Step 1: Verify Configuration
Run GET /api/admin/meta/diagnostics to check status

### Step 2: Fix Facebook App Configuration
The diagnostics will show which checks are failing:
1. Go to Facebook App Dashboard
2. Navigate to Webhooks section
3. Verify Callback URL matches: [your-api-url]/api/webhooks/meta
4. Copy the Verify Token from config and enter it in Facebook
5. Ensure "subscribe app" checkbox is checked for pages

### Step 3: Manual Verification
Even with the fixes, these manual steps are required:
1. Create/get your Meta Business Suite app
2. Add /api/webhooks/meta as webhook callback URL
3. Use the Verify Token from appsettings.json
4. Subscribe the app to webhook events
5. Verify test messages are delivered

## Files Modified

1. src/api/PharmaChat.Api/appsettings.json - Updated Meta credentials
2. src/api/PharmaChat.Api/Endpoints/MetaEndpoints.cs - Added HTML callbacks and diagnostics
3. src/api/PharmaChat.Api/Services/MetaService.cs - Added subscription verification

## Verification Checklist

✅ [ ] Real Meta credentials in appsettings.json
✅ [ ] OAuth callback returns HTML pages
✅ [ ] Diagnostics endpoint returns proper JSON response
✅ [ ] Webhook subscription verification works
✅ [ ] Build succeeds with no errors
