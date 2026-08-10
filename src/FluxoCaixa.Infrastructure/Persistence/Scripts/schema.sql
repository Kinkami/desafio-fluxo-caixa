CREATE TABLE IF NOT EXISTS Lancamentos (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Data TEXT NOT NULL,
    ValorCentavos INTEGER NOT NULL,
    Tipo TEXT NOT NULL,
    CriadoEm TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_Lancamentos_Data ON Lancamentos (Data);

CREATE TABLE IF NOT EXISTS ConsolidacoesDiarias (
    Data TEXT PRIMARY KEY,
    TotalCreditosCentavos INTEGER NOT NULL,
    TotalDebitosCentavos INTEGER NOT NULL,
    SaldoCentavos INTEGER NOT NULL,
    UltimoLancamentoIdConsolidado INTEGER NOT NULL,
    ConsolidadoEm TEXT NOT NULL
);
