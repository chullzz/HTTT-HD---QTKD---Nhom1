import React, { useState } from 'react';
import AppLayout from './components/layout/AppLayout';
import CustomerPage from './pages/CustomerPage';
import ContractPage from './pages/ContractPage';
import { MOCK_CUSTOMERS } from './data/mockData';

export default function App() {
  // Current active main section: 'customers' or 'contracts'
  const [activeModule, setActiveModule] = useState('customers');

  // Customer selected for contract creation
  const [selectedCustomerForContract, setSelectedCustomerForContract] = useState(MOCK_CUSTOMERS[0]);

  // Navigate to contract creation from customer profile
  const handleCreateContractFromCustomer = (customer) => {
    setSelectedCustomerForContract(customer);
    setActiveModule('contracts');
  };

  // Navigate to customer detail from contract
  const handleOpenCustomerDetail = (customer) => {
    setSelectedCustomerForContract(customer);
    setActiveModule('customers');
  };

  return (
    <AppLayout
      activeModule={activeModule}
      onSelectModule={(mod) => setActiveModule(mod)}
    >
      {activeModule === 'customers' ? (
        <CustomerPage
          onCreateContractForCustomer={handleCreateContractFromCustomer}
        />
      ) : (
        <ContractPage
          preSelectedCustomer={selectedCustomerForContract}
          onOpenCustomerDetail={handleOpenCustomerDetail}
        />
      )}
    </AppLayout>
  );
}
