from nn import NNTraining

# Enable incremental learning (load existing weights from MLClassifierTriadDigit.cs)
training = NNTraining(inputFile='ml-triad.json', outputFile='ml-triad.txt')
training.run(numHidden1=64, numEpochs=200, useIncremental=True)
