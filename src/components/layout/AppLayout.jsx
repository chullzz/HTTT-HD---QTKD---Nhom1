import React from 'react';
import Sidebar from './Sidebar';
import Header from './Header';
import Footer from './Footer';

export default function AppLayout({ 
  activeModule, 
  onSelectModule, 
  breadcrumbDetail,
  topBanner,
  children 
}) {
  return (
    <div className="min-h-screen bg-[#F8FAFC] font-sans text-[#0F172A] flex flex-col">
      {/* Optional Top Notification/Test helper bar */}
      {topBanner}

      {/* Shared Persistent Sidebar */}
      <Sidebar 
        activeModule={activeModule} 
        onSelectModule={onSelectModule} 
      />

      {/* Main Canvas Area */}
      <div className="ml-[260px] flex flex-col min-h-screen flex-1">
        {/* Shared Persistent Header */}
        <Header 
          activeModule={activeModule} 
          breadcrumbDetail={breadcrumbDetail} 
        />

        {/* Dynamic Page Content */}
        <main className="flex-1 p-6 md:p-8 max-w-[1600px] w-full mx-auto">
          {children}
        </main>

        {/* Shared Persistent Footer */}
        <Footer />
      </div>
    </div>
  );
}

