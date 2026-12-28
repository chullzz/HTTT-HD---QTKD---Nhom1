import test from 'node:test';
import assert from 'node:assert/strict';
import { getNotificationPath } from '../src/services/notificationLinks.js';

const path = (notificationType, relatedEntityType, relatedEntityId = 'id-1') =>
  getNotificationPath({ notificationType, relatedEntityType, relatedEntityId });

test('links each related entity to its page', () => {
  assert.equal(path('DocumentConfirmed', 'Contract'), '/hop-dong/id-1');
  assert.equal(path('DocumentConfirmed', 'Addendum'), '/hop-dong/id-1');
  assert.equal(path('ApprovalRevision', 'PriceList'), '/bang-gia/id-1');
  assert.equal(path('PaymentSheetApproved', 'PaymentSheet'), '/bang-thanh-toan/id-1');
  assert.equal(path('SigningRequested', 'EsignSession'), '/ky-dien-tu/id-1');
  assert.equal(path('ProductionPeriodLocked', 'ProductionPeriod'), '/doi-soat-san-luong?periodId=id-1');
});

test('pending approvals open the approval inbox', () => {
  assert.equal(path('ApprovalPending', 'Contract'), '/ho-so-cho-duyet');
});

test('customer requests link by type, or not at all when no internal page exists', () => {
  assert.equal(path('ServiceRegistrationSubmitted', 'CustomerRequest'), '/yeu-cau-dang-ky');
  assert.equal(path('ReceivableReconciliationRequested', 'CustomerRequest'), '/doi-chieu-cong-no?id=id-1');
  assert.equal(path('ContractChangeRequested', 'CustomerRequest'), null);
  assert.equal(path('PaymentSheetApproved', 'PaymentSheet', null), null);
  assert.equal(path('Other', null, null), null);
});
