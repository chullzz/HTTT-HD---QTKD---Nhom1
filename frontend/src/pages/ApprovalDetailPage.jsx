import React from 'react';
import { useParams } from 'react-router';
import ApprovalInstanceReview from '../components/approval/ApprovalInstanceReview';

export default function ApprovalDetailPage() {
  const { instanceId } = useParams();
  return <ApprovalInstanceReview instanceId={instanceId} />;
}
