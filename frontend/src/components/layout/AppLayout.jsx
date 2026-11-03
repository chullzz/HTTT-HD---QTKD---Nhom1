import React from 'react';
import { Outlet } from 'react-router';
import Sidebar from './Sidebar';
import Header from './Header';
import Footer from './Footer';

export default function AppLayout() {
  return (
    <div className="min-h-screen bg-[#F8FAFC] font-sans text-[#0F172A] flex flex-col">
      {/* Shared Persistent Sidebar */}
      <Sidebar />

      {/* Main Canvas Area */}
      <div className="ml-[260px] flex flex-col min-h-screen flex-1">
        {/* Shared Persistent Header */}
        <Header />

        {/* Trang hiện tại theo URL (src/routes.jsx) */}
        <main className="flex-1 p-6 md:p-8 max-w-[1600px] w-full mx-auto">
          <Outlet />
        </main>

        {/* Shared Persistent Footer */}
        <Footer />
      </div>
    </div>
  );
}
