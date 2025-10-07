# .NET Data Ingestion & Notification Service

This project is a **production-style .NET 8 background service** demonstrating how to build a clean, scalable, and asynchronous data-ingestion pipeline with real-time notifications.

It’s a sanitized version of an actual production implementation — proprietary names and logic have been replaced for confidentiality, but the **architecture, coding patterns, and structure are authentic** and reflect my professional backend development practices.

---

## 🚀 Features

- Built on **.NET 8** with modern async/await patterns  
- Uses **Dependency Injection (DI)** and scoped lifetimes correctly  
- Demonstrates **BackgroundService orchestration** with retry and delay loops  
- Implements **EF Core data access** with `Include`, `ThenInclude`, and async LINQ queries  
- Shows **notification dispatch** (push/email) and **event logging**  
- Includes **logging, error handling**, and **clean separation of concerns**

---

## 🧩 Architecture Overview

