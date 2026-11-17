import '@ant-design/v5-patch-for-react-19';
import React from 'react';
import ReactDOM from 'react-dom/client';
import { BrowserRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { App as AntApp, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import App from './App';
import ErrorBoundary from './components/layout/ErrorBoundary';
import { ApiError } from './api/http';
import { themeConfig } from './theme/tokens';
import './theme/theme.css';
import './theme/auth.css';
import './theme/skeleton.css';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // 瞬时失败自动重试一次；4xx 是确定性失败，重试没有意义
      retry: (failureCount, error) => {
        if (failureCount >= 1) {
          return false;
        }

        if (error instanceof ApiError) {
          return error.status === 0 || error.status >= 500;
        }

        return true;
      },
      staleTime: 15_000,
      refetchOnWindowFocus: false,
    },
  },
});

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    <ConfigProvider
      locale={zhCN}
      theme={themeConfig}
      button={{ autoInsertSpace: false }}
      form={{ requiredMark: false }}
    >
      <AntApp>
        <QueryClientProvider client={queryClient}>
          <ErrorBoundary>
            <BrowserRouter>
              <App />
            </BrowserRouter>
          </ErrorBoundary>
        </QueryClientProvider>
      </AntApp>
    </ConfigProvider>
  </React.StrictMode>,
);
